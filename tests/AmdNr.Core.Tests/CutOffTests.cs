using System.Runtime.InteropServices;
using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>An install or uninstall that ends in the middle (the process killed, the power gone, a file somebody holds):
/// what is on disk at that moment, and what the next uninstall makes of it.</summary>
public class CutOffTests
{
    // Written in this order: the first one is large, so there is a middle to look at.
    private const string Large = "LmxxfNrRuntime.dll", Small = "OptiScaler/libxess.dll";

    private static readonly byte[] Theirs = [9, 9, 9], One = [1], Two = [2];

    private static void Apply(string game, params (string Name, Blob Bytes)[] files) =>
        Transaction.Apply(game, "OptiScaler", Route.X64,
            new SortedDictionary<string, Blob>(files.ToDictionary(f => f.Name, f => f.Bytes), StringComparer.Ordinal), []);

    private static string LargeFile(string tag)
    {
        var path = Path.Combine(Fixture.Temp(tag), "large.bin");
        var piece = new byte[1 << 20];
        new Random(7).NextBytes(piece);
        using var f = File.Create(path);
        for (var i = 0; i < 160; i++) f.Write(piece);
        return path;
    }

    private static bool Is(string path, byte[] bytes)
    {
        try { return new FileInfo(path).Length == bytes.Length && File.ReadAllBytes(path).SequenceEqual(bytes); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The folder as it is while <paramref name="install"/> writes its first file, which is what a killed process leaves.</summary>
    private static string Cut(string game, Action install)
    {
        var copy = Fixture.Temp("cut-copy");
        var record = Path.Combine(game, Engine.ManifestNameX64);
        var running = Task.Run(install);
        while (true)
        {
            Assert.False(running.IsCompleted, $"it finished before it could be looked at: {running.Exception}");
            try
            {
                // Shared for everything: the install renames over this file.
                using var now = new StreamReader(new FileStream(record, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                if (now.ReadToEnd().Contains("\"installing\"")) break;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            Thread.Sleep(1);
        }
        foreach (var file in Fixture.Walk(game).ToList())
        {
            var to = Path.Combine(copy, Path.GetRelativePath(game, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            for (var done = false; !done;)
                try
                {
                    File.Copy(file, to, overwrite: true);
                    done = true;
                }
                catch (FileNotFoundException) { done = true; } // moved since the listing
                catch (IOException) when (file.Contains(".new")) // being written: half of it
                {
                    File.WriteAllBytes(to, [0]);
                    done = true;
                }
                catch (IOException) { Thread.Sleep(1); } // being moved
        }
        Assert.False(running.IsCompleted, "it finished while it was looked at");
        running.Wait();
        return copy;
    }

    /// <summary>The files an update had not reached are still the last version's, not the player's.</summary>
    [Fact]
    public void AnUpdateCutOffLeavesNothingOfTheVersionBefore()
    {
        var game = Fixture.Temp("cut-update");
        Apply(game, (Large, One), (Small, One));
        var large = LargeFile("cut-update-src");
        var cut = Cut(game, () => Apply(game, (Large, Blob.OfFile(large)), (Small, Two)));
        Assert.Equal(One, File.ReadAllBytes(Path.Combine(cut, Small)));

        var report = Work.Uninstall(cut, Preset.OptiScaler);
        Assert.False(report.Failed, report.ToLog("uninstall"));
        Assert.Null(GameScanner.InstalledAs(cut));
        Assert.False(File.Exists(Path.Combine(cut, Small)));
    }

    /// <summary>What an install cut off had moved aside, or was writing, is not left in the game's folder for good.</summary>
    [Fact]
    public void NothingOfTheCutOffInstallStaysInTheBackupFolder()
    {
        var game = Fixture.Temp("cut-left");
        File.WriteAllBytes(Path.Combine(game, Large), Theirs);
        var large = LargeFile("cut-left-src");
        var cut = Cut(game, () => Apply(game, (Large, Blob.OfFile(large)), (Small, Two)));

        var report = Work.Uninstall(cut, Preset.OptiScaler);
        Assert.False(report.Failed, report.ToLog("uninstall"));
        Assert.Equal(Theirs, File.ReadAllBytes(Path.Combine(cut, Large)));
        Assert.False(Directory.Exists(Path.Combine(cut, Engine.BackupDir)), string.Join("\n", Fixture.Walk(cut)));
    }

    /// <summary>Nor what one cut off after its record was done, or before it was renamed into place, had still to delete.</summary>
    [Fact]
    public void NothingOfAnInstallCutOffAtTheVeryEndStaysEither()
    {
        var game = Fixture.Temp("cut-end");
        Apply(game, (Small, One));
        var aside = Path.Combine(game, Engine.BackupDir, "1798012800000000000.rollback", Small);
        Directory.CreateDirectory(Path.GetDirectoryName(aside)!);
        File.WriteAllBytes(aside, Two);
        File.WriteAllBytes(Path.Combine(game, Engine.ManifestNameX64 + ".tmp"), One);
        Assert.False(Work.Uninstall(game, Preset.OptiScaler).Failed);
        Assert.Empty(Fixture.Walk(game));
    }

    /// <summary>At no moment is there half a DLL under the name the game loads.</summary>
    [Fact]
    public void AFileIsNeverThereByHalf()
    {
        var game = Fixture.Temp("cut-half");
        var large = LargeFile("cut-half-src");
        var whole = new FileInfo(large).Length;
        var blob = Blob.OfFile(large);
        var running = Task.Run(() => Apply(game, (Large, blob)));
        var least = long.MaxValue;
        while (!running.IsCompleted)
            if (new FileInfo(Path.Combine(game, Large)) is { Exists: true } now) least = Math.Min(least, now.Length);
        running.Wait();
        Assert.True(least == long.MaxValue || least == whole, $"seen with {least} of {whole} bytes");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string link, string existing, IntPtr security);

    /// <summary>Uninstall puts the player's file back in one step: written over ours a piece at a time, an uninstall cut
    /// off left half of it. A second name for our file sees such a write.</summary>
    [Fact]
    public void ThePlayersFileComesBackInOneStep()
    {
        var game = Fixture.Temp("cut-back");
        var dxgi = Path.Combine(game, "dxgi.dll");
        File.WriteAllBytes(dxgi, Theirs);
        Apply(game, ("dxgi.dll", One));
        var link = Path.Combine(Fixture.Temp("cut-back-link"), "link.dll");
        Assert.True(CreateHardLinkW(link, dxgi, IntPtr.Zero));

        Transaction.Uninstall(game, Route.X64, removeConfigs: true, []);
        Assert.Equal(Theirs, File.ReadAllBytes(dxgi));
        Assert.Equal(One, File.ReadAllBytes(link));
        Assert.DoesNotContain(Fixture.Walk(game), f => f != dxgi);
    }

    /// <summary>A file the rollback cannot put back, because something opened ours in the meantime, comes back with the next
    /// uninstall, and nobody is told that nothing was left.</summary>
    [Fact]
    public void AFileTheRollbackCannotPutBackIsNotForgotten()
    {
        var game = Fixture.Temp("cut-held");
        var first = Path.Combine(game, Large);
        File.WriteAllBytes(first, Theirs);
        var large = LargeFile("cut-held-src");
        var bad = Blob.OfFile(large, new string('a', 64));
        InstallException? failed = null;
        var running = Task.Run(() => failed = Assert.Throws<InstallException>(() => Apply(game, (Large, One), (Small, bad))));
        FileStream? held = null;
        while (held is null && !running.IsCompleted)
            if (Is(first, One))
                try { held = new FileStream(first, FileMode.Open, FileAccess.Read, FileShare.Read); }
                catch (IOException) { }
        Assert.NotNull(held);
        using (held) running.Wait();
        Assert.Equal(One, File.ReadAllBytes(first));
        Assert.DoesNotContain("Nothing was left half-written", Work.RolledBack(failed!));

        var report = Work.Uninstall(game, Preset.OptiScaler);
        Assert.False(report.Failed, report.ToLog("uninstall"));
        Assert.Equal(Theirs, File.ReadAllBytes(first));
        Assert.False(Directory.Exists(Path.Combine(game, Engine.BackupDir)));
        Assert.Null(GameScanner.InstalledAs(game));
    }

    /// <summary>An uninstall over an install cut off in the middle: half a DLL under the proxy's name goes and what was there comes
    /// back, and a whole one is another mod the player put there, which stays. It stayed recorded, and the game installed for ever.</summary>
    [Theory]
    [InlineData(false, false), InlineData(false, true), InlineData(true, false), InlineData(true, true)]
    public void AnUninstallAfterACutTellsHalfADllFromAMod(bool reFramework, bool half)
    {
        var game = Fixture.Temp("cut-mod");
        File.WriteAllBytes(Path.Combine(game, "re9.exe"), Fixture.PeWithImports(true, ["d3d12.dll", "dxgi.dll"]));
        var (src, pins) = reFramework ? ReFrameworkTests.Payloads("cut-mod") : OptiScalerRouteTests.Payloads("cut-mod");
        var (dll, record) = reFramework ? (Work.ReFrameworkDll, Engine.ReFrameworkManifestName) : ("dxgi.dll", Engine.ManifestNameX64);
        (dll, record) = (Path.Combine(game, dll), Path.Combine(game, record));
        var before = Fixture.PeWithImports(true, ["kernel32.dll", .. reFramework ? new[] { ReFrameworkTests.Mark } : []]);
        File.WriteAllBytes(dll, before);
        var report = Work.Install(game, src, Preset.OptiScaler, pins, proxy: "dxgi.dll");
        Assert.False(report.Failed, report.ToLog("install"));
        File.WriteAllText(record, File.ReadAllText(record).Replace("\"installed\"", "\"installing\""));
        Versioned.Write(dll, "Some Mod", "1.0.0");
        var mod = File.ReadAllBytes(dll);
        if (half) File.WriteAllBytes(dll, mod[..(mod.Length / 2)]);

        report = Work.Uninstall(game, Preset.OptiScaler);
        Assert.False(report.Failed, report.ToLog("uninstall"));
        Assert.Equal(half ? before : mod, File.ReadAllBytes(dll));
        Assert.Null(GameScanner.InstalledAs(game));
    }

    /// <summary>An update cut off by 1.0.4 or older: the record does not say whose the files it had not reached are, nor half of one.
    /// They stayed recorded, and the game installed for ever. They go, and a copy stays of a whole one.</summary>
    [Theory]
    [InlineData(true), InlineData(false)]
    public void AnUpdateAnOlderAppWasCutOffInComesOut(bool whole)
    {
        var game = Fixture.Temp("cut-older");
        Apply(game, (Large, One), (Small, One));
        var record = Path.Combine(game, Engine.ManifestNameX64);
        File.WriteAllText(record, File.ReadAllText(record).Replace("\"installed\"", "\"installing\""));
        Versioned.Write(Path.Combine(game, Small), "Older", "1.0.0");
        var older = File.ReadAllBytes(Path.Combine(game, Small));
        if (!whole) File.WriteAllBytes(Path.Combine(game, Small), older[..(older.Length / 2)]);

        var report = Work.Uninstall(game, Preset.OptiScaler);
        Assert.False(report.Failed, report.ToLog("uninstall"));
        Assert.Null(GameScanner.InstalledAs(game));
        Assert.False(File.Exists(Path.Combine(game, Small)));
        Assert.Equal(whole ? 1 : 0, Fixture.Walk(game).Count());
        Assert.All(Fixture.Walk(game), f => Assert.Equal(older, File.ReadAllBytes(f)));
    }

    /// <summary>Up to 1.0.4 an uninstall wrote the original back over the DLL it took out: cut off there, half of the player's
    /// file was taken for a mod of theirs, and the whole one stayed in the backup.</summary>
    [Theory]
    [InlineData(0, null), InlineData(2, null), InlineData(2, "dxgi.dll"), InlineData(2, "winmm.dll")]
    public void AnUninstallCutOffPuttingAFileBackIsFinished(int part, string? installAs)
    {
        var game = Fixture.Temp("cut-back");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d12.dll", "dxgi.dll"]));
        var (src, pins) = OptiScalerRouteTests.Payloads("cut-back");
        var dll = Path.Combine(game, "dxgi.dll");
        Versioned.Write(dll, "Some Mod", "1.0.0");
        var mod = File.ReadAllBytes(dll);
        var report = Work.Install(game, src, Preset.OptiScaler, pins, proxy: "dxgi.dll");
        Assert.False(report.Failed, report.ToLog("install"));
        File.WriteAllBytes(dll, part == 0 ? [] : mod[..(mod.Length / part)]);
        if (installAs is not null)
        {
            report = Work.Install(game, src, Preset.OptiScaler, pins, proxy: installAs);
            Assert.False(report.Failed, report.ToLog("install over it"));
        }

        report = Work.Uninstall(game, Preset.OptiScaler);
        Assert.False(report.Failed, report.ToLog("uninstall"));
        Assert.Equal(mod, File.ReadAllBytes(dll));
        Assert.Null(GameScanner.InstalledAs(game));
    }

    /// <summary>An update that fails while a program looks at what it had written, or at the record: the rollback waits, and
    /// both are the version before again.</summary>
    [Theory]
    [InlineData(false), InlineData(true)]
    public void ARollbackPutsEverythingBackWhileSomebodyReads(bool theRecord)
    {
        var game = Fixture.Temp("cut-rollback");
        var (first, record) = (Path.Combine(game, Large), Path.Combine(game, Engine.ManifestNameX64));
        Apply(game, (Large, One), (Small, One));
        var before = File.ReadAllBytes(record);
        var bad = Blob.OfFile(LargeFile("cut-rollback-src"), new string('a', 64));
        Task<InstallException> Start() => Task.Run(() => Assert.Throws<InstallException>(() => Apply(game, (Large, Two), (Small, bad))));
        var running = Start();
        // On a busy machine it can be over before it is looked at: everything is back, so it goes again.
        while (!Is(first, Two)) if (running.IsCompleted) running = Start();
        using (new FileStream(theRecord ? record : first, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            // Until the rollback is under way.
            while (Directory.GetDirectories(Path.Combine(game, Engine.BackupDir), "*.new").Length > 0) Thread.Sleep(1);
            Thread.Sleep(200);
        }
        Assert.False(running.Result.HalfWritten);
        Assert.Equal(One, File.ReadAllBytes(first));
        Assert.Equal(before, File.ReadAllBytes(record));
    }

    /// <summary>Whoever reads the record as it is replaced (an antivirus, a backup) makes the install wait, not fail.</summary>
    [Fact]
    public void SomebodyReadingTheRecordDoesNotStopAnUpdate()
    {
        var game = Fixture.Temp("cut-read");
        Apply(game, (Small, One));
        Task update;
        using (new FileStream(Path.Combine(game, Engine.ManifestNameX64), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            update = Task.Run(() => Apply(game, (Small, Two)));
            Thread.Sleep(300);
        }
        update.Wait();
        Assert.Equal(Two, File.ReadAllBytes(Path.Combine(game, Small)));
    }

    /// <summary>An install that failed and went back whole leaves no copies: the folder is as it was.</summary>
    [Theory]
    [InlineData(true), InlineData(false)]
    public void AnInstallThatWentBackLeavesNoCopies(bool beforeWriting)
    {
        var game = Fixture.Temp("cut-copies");
        File.WriteAllBytes(Path.Combine(game, "dxgi.dll"), Theirs);
        var payload = Path.Combine(Fixture.Temp("cut-copies-src"), "x.dll");
        File.WriteAllBytes(payload, Two);
        Assert.Throws<InstallException>(() => Apply(game, ("dxgi.dll", One),
            beforeWriting ? ("not one of ours.dll", Two) : ("winmm.dll", Blob.OfFile(payload, new string('a', 64)))));
        Assert.Equal(["dxgi.dll"], Fixture.Walk(game).Select(f => Path.GetRelativePath(game, f)));
        Assert.Equal(Theirs, File.ReadAllBytes(Path.Combine(game, "dxgi.dll")));
        Assert.False(Directory.Exists(Path.Combine(game, Engine.BackupDir)));
    }

    /// <summary>A copy that failed for another reason (a full disk, a source that will not read) is not put down to a
    /// program that has the file open: the only one that had was this app.</summary>
    [Fact]
    public void ACopyThatFailedIsNotBlamedOnAnOpenFile()
    {
        var dir = Fixture.Temp("cut-reason");
        var from = Path.Combine(dir, "from.bin");
        File.WriteAllBytes(from, new byte[4096]);
        using var held = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        held.Lock(0, 4096);
        var error = Assert.Throws<InstallException>(() => Engine.CopyVerified(from, Path.Combine(dir, "to.dll"), new string('a', 64), "to.dll"));
        Assert.DoesNotContain("open by another program", error.Message);
        Assert.Contains("Cannot write", error.Message);
    }
}
