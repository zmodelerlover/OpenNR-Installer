// The part of the self-test only a Linux disk and a Linux kernel can answer: permissions, links, a program that has the
// game's files mapped, and an install cut off in the middle.

using System.Diagnostics;
using System.IO.MemoryMappedFiles;

namespace AmdNr.Core;

public sealed partial class SelfTest
{
    /// <summary>What the process started with <see cref="HoldFlag"/> does: maps the file, says so, and waits to be ended.</summary>
    public static int Hold(string file)
    {
        using var mapped = MemoryMappedFile.CreateFromFile(file, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        using var view = mapped.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        view.ReadByte(0);
        Console.WriteLine("holding");
        Thread.Sleep(TimeSpan.FromMinutes(2));
        return 0;
    }

    /// <summary>With the game running an install is refused, and nothing changes. The stand-in is this program with the
    /// game's executable mapped, under the command line Wine gives a game.</summary>
    private void Running(string src, PayloadPins pins)
    {
        Check("refuses while the game runs, and sees it end", () =>
        {
            if (OperatingSystem.IsWindows() || Environment.ProcessPath is not { } self) { Skip("needs Linux"); return null; }
            var before = Snapshot(_root);
            using var game = Process.Start(new ProcessStartInfo(self, [HoldFlag, Exe, @"Z:\nowhere\ACAO.EXE"]) { RedirectStandardOutput = true })!;
            try
            {
                var said = game.StandardOutput.ReadLineAsync();
                if (!said.Wait(20_000) || said.Result != "holding") return "the stand-in did not start";
                var running = Work.RunningFrom(Exe, Preset.OptiScaler);
                if (running.All(p => p.Pid != game.Id)) return $"not seen: {string.Join(", ", running)}";
                if (!Engine.SameProcess(game, running.First(p => p.Pid == game.Id).Started)) return "its start time does not match";
                if (!Work.Install(Exe, src, Preset.OptiScaler, pins, daniel: false).Failed) return "installed over a running game";
                if (Difference(before, Snapshot(_root)) is { } changed) return changed;
            }
            finally
            {
                game.Kill();
                game.WaitForExit();
            }
            return Work.RunningFrom(Exe, Preset.OptiScaler).Count == 0 ? null : "still seen after it ended";
        });
    }

    private void OnALinuxDisk(string src, PayloadPins pins, SortedDictionary<string, string> before)
    {
        void OnLinux(string what, Func<string?> test) => Check(what, () =>
        {
            if (OperatingSystem.IsWindows()) Skip("needs Linux");
            return test() ?? Difference(before, Snapshot(_root));
        });
        // Root writes anywhere, so these say nothing as root.
        void AsUser(string what, Func<string?> test) => OnLinux(what, () =>
        {
            if (Environment.IsPrivilegedProcess) Skip("running as root");
            return test();
        });

        OnLinux("the disk tells upper case from lower", () => { if (!CaseSensitive) Skip("this one does not (exFAT, NTFS, casefold)"); return null; });
        OnLinux("the free space can be read", () => Engine.FreeBytes(Bin) is > 0 ? null : "no answer");
        OnLinux("a file put in by link in the cache is one file on disk", () =>
        {
            var (a, b) = (Path.Combine(_root, "a"), Path.Combine(_root, "b"));
            File.WriteAllText(a, "1");
            try
            {
                if (!PayloadCache.TryHardLink(a, b)) return "no hard link here: the cache copies instead";
                File.AppendAllText(a, "2");
                return File.ReadAllText(b) == "12" ? null : "two files";
            }
            finally { File.Delete(a); File.Delete(b); }
        });
        OnLinux("does not write through a link in the game's folder", () =>
        {
            var link = Path.Combine(Bin, "OptiScaler");
            Directory.CreateSymbolicLink(link, Path.Combine(_root, "outside"));
            try
            {
                var report = Work.Install(Exe, src, Preset.OptiScaler, pins, daniel: false);
                if (!report.Failed) return "installed through it";
            }
            finally { File.Delete(link); }
            return null;
        });
        AsUser("an install that fails halfway leaves nothing", () =>
        {
            // opensr\ is there and takes no files: everything before it is already written by then.
            var shut = Directory.CreateDirectory(Path.Combine(Bin, "opensr")).FullName;
            Disk.SetMode(shut, 0b101_101_101);
            try
            {
                var report = Work.Install(Exe, src, Preset.OptiScaler, pins, daniel: false);
                return !report.Failed ? "did not fail" : report.ToLog("").Contains("rolled itself back") ? null : report.ToLog("");
            }
            finally
            {
                Disk.SetMode(shut, 0b111_101_101);
                Directory.Delete(shut);
            }
        });
        AsUser("a folder that takes no writes is refused with a reason", () =>
        {
            Disk.SetMode(Bin, 0b101_101_101);
            try
            {
                var report = Work.Preflight(Exe, src, Preset.OptiScaler, pins, daniel: false);
                return report.ToLog("").Contains("Give your user write permission") ? null : report.ToLog("no reason given");
            }
            finally { Disk.SetMode(Bin, 0b111_101_101); }
        });
    }
}
