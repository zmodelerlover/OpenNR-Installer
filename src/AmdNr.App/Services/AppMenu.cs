// Linux: the installer in the desktop's list of apps, for someone who does not want to keep it portable.
// The executable and the json files beside it are copied to $XDG_DATA_HOME/OpenNR (~/.local/share/OpenNR),
// a folder the user can write, so a later self-update can replace the copy in place; a .desktop entry
// points at it, and the app icon goes into the user's hicolor theme. Removing takes all three away.
// The data folder (AppPaths.Home) is not touched either way.

using System.Diagnostics;
using Avalonia.Platform;
using AmdNr.Core;

namespace AmdNr.App;

internal static class AppMenu
{
    private const string Id = "opennr-installer";
    private static readonly string[] Beside = ["payload.json", "api-db.json", "config.json"];
    private static readonly int[] Sizes = [16, 24, 32, 48, 64, 128, 256]; // the hicolor sizes app.ico has

    public static bool Applies => OperatingSystem.IsLinux();

    private static string Data => Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } d && Path.IsPathRooted(d)
        ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");

    public static string Folder => Path.Combine(Data, "OpenNR");
    private static string Entry => Path.Combine(Data, "applications", Id + ".desktop");
    private static string Icon(int size) => Path.Combine(Data, "icons", "hicolor", $"{size}x{size}", "apps", Id + ".png");

    public static bool Installed => Applies && File.Exists(Entry);

    /// <summary>Copies the app, writes the entry and the icons. Throws IOException / UnauthorizedAccessException.</summary>
    public static void Add()
    {
        var exe = Environment.ProcessPath ?? throw new IOException("no executable path");
        var here = Path.GetDirectoryName(exe)!;
        var target = Path.Combine(Folder, Path.GetFileName(exe));
        Directory.CreateDirectory(Folder);
        if (!Engine.SamePath(here, Folder))
        {
            // Beside the target first, then renamed over it: a copy that is running keeps its old inode.
            File.Copy(exe, target + ".new", true);
            File.Move(target + ".new", target, true);
            foreach (var name in Beside)
                if (File.Exists(Path.Combine(here, name))) File.Copy(Path.Combine(here, name), Path.Combine(Folder, name), true);
        }
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(target, (UnixFileMode)0b111_101_101); // 0755

        // An entry without its picture is still an entry.
        try { WriteIcons(); }
        catch (Exception e) when (e is InvalidOperationException or FileNotFoundException) { }
        Directory.CreateDirectory(Path.GetDirectoryName(Entry)!);
        File.WriteAllText(Entry, string.Join('\n',
            "[Desktop Entry]",
            "Type=Application",
            "Name=OpenNR Installer",
            "Comment=Installs OpenNR neural rendering into PC games",
            "Exec=" + Quote(target),
            "Icon=" + Id,
            "Terminal=false",
            "Categories=Game;Utility;",
            "StartupWMClass=" + LinuxFrameRate.WmClass,
            ""));
        Refresh();
    }

    /// <summary>The entry, the icons and the files Add copied, and the folder when nothing else is in it (someone
    /// could have pointed the data folder there). The copy may be the one running: Linux lets it go on.</summary>
    public static void Remove()
    {
        var copied = Beside.Append(Path.GetFileName(Environment.ProcessPath ?? "OpenNR-Installer")).Append("OpenNR-Installer")
            .SelectMany(name => new[] { name, name + AppUpdater.OldSuffix, name + ".new" }).Select(name => Path.Combine(Folder, name));
        foreach (var file in Sizes.Select(Icon).Append(Entry).Concat(copied))
            if (File.Exists(file)) File.Delete(file);
        if (Directory.Exists(Folder) && !Directory.EnumerateFileSystemEntries(Folder).Any()) Directory.Delete(Folder);
        Refresh();
    }

    /// <summary>app.ico holds a PNG per size; each one standard to hicolor is written out as it is.</summary>
    private static void WriteIcons()
    {
        using var stream = AssetLoader.Open(new Uri("avares://OpenNR-Installer/Assets/app.ico"));
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var ico = memory.ToArray();
        int count = BitConverter.ToUInt16(ico, 4);
        for (var i = 0; i < count; i++)
        {
            var at = 6 + 16 * i;
            var size = ico[at] == 0 ? 256 : ico[at];
            if (!Sizes.Contains(size)) continue;
            var path = Icon(size);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, ico.AsSpan(BitConverter.ToInt32(ico, at + 12), BitConverter.ToInt32(ico, at + 8)).ToArray());
        }
    }

    /// <summary>Exec quoting from the desktop entry spec: the whole path in double quotes, with ", `, $ and \
    /// escaped; the backslashes doubled once more because the value is itself a string with escapes.</summary>
    private static string Quote(string path)
    {
        var quoted = path.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("`", "\\`").Replace("$", "\\$");
        return "\"" + quoted.Replace("\\", "\\\\") + "\"";
    }

    /// <summary>update-desktop-database when the system has it; menus that watch the folder do not need it.</summary>
    private static void Refresh()
    {
        try
        {
            using var run = Process.Start(new ProcessStartInfo("update-desktop-database", [Path.GetDirectoryName(Entry)!])
                { RedirectStandardOutput = true, RedirectStandardError = true });
            run?.WaitForExit(5000);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }
}
