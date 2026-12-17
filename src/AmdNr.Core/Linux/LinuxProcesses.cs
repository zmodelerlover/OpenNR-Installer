// The games running under Wine or Proton, read from /proc. There a game is not its own executable: /proc/<pid>/exe is
// Wine's loader, the name is cut at 15 characters, and the path in the command line is the Windows one
// (Z:\home\me\Game.exe). What says it for certain is /proc/<pid>/maps: Wine maps every EXE and DLL it loads from its
// file, the game's and ours alike. A disk mounted noexec makes Wine read them instead, and then the command line is
// all there is.

namespace AmdNr.Core;

public static class LinuxProcesses
{
    /// <param name="Files">What it has mapped from disk.</param>
    /// <param name="Prefix">The Wine prefix it runs in, from its environment.</param>
    public sealed record Process(int Pid, string[] Args, HashSet<string> Files, string? Cwd, string? Prefix)
    {
        /// <summary>The Windows program it runs, by the first argument that names one, and whether that is the process
        /// itself rather than something that starts it (Steam's reaper, the Proton script).</summary>
        public string? Program => Args.FirstOrDefault(IsExe);
        public bool IsGame => Args.Length > 0 && IsExe(Args[0]);
        public string Name => Program is { } p ? p[(p.LastIndexOfAny(['\\', '/']) + 1)..] : Args.Length > 0 ? Path.GetFileName(Args[0]) : "?";
    }

    private static readonly Lock Gate = new();
    private static (string Proc, DateTime At, IReadOnlyList<Process> List) _last = ("", default, []);

    /// <summary>Every Wine process this person can see, read again when the last look is over a second old: one check
    /// asks about hundreds of files.</summary>
    public static IReadOnlyList<Process> All()
    {
        lock (Gate)
        {
            if (_last.Proc == Host.Proc && DateTime.UtcNow - _last.At < TimeSpan.FromSeconds(1)) return _last.List;
            _last = (Host.Proc, DateTime.UtcNow, Read(Host.Proc));
            return _last.List;
        }
    }

    /// <summary>Drops the last look: something was just closed.</summary>
    public static void Forget()
    {
        lock (Gate) _last = ("", default, []);
    }

    private static bool IsExe(string arg) => arg.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    internal static IReadOnlyList<Process> Read(string proc)
    {
        var found = new List<Process>();
        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories(proc).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return found; }
        foreach (var dir in dirs)
        {
            if (!int.TryParse(Path.GetFileName(dir), out var pid) || pid == Environment.ProcessId) continue;
            try
            {
                var args = File.ReadAllText(Path.Combine(dir, "cmdline")).Split('\0', StringSplitOptions.RemoveEmptyEntries);
                if (args.Length == 0 || !(args.Any(IsExe) || args[0].Contains("wine", StringComparison.OrdinalIgnoreCase))) continue;
                found.Add(new Process(pid, args, Maps(Path.Combine(dir, "maps")), Link(Path.Combine(dir, "cwd")),
                    Prefix(Path.Combine(dir, "environ"))));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Gone meanwhile, or another person's.
            }
        }
        return found;
    }

    /// <summary>"7f00-7f01 r--p 00000000 00:2a 1234    /home/me/Game/Game.exe": the sixth field on is the file.</summary>
    internal static HashSet<string> Maps(string file)
    {
        var files = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            foreach (var line in File.ReadLines(file))
                if (line.Split(' ', 6) is [.., var last] parts && parts.Length == 6 && last.TrimStart() is { Length: > 0 } path && path[0] != '[')
                    files.Add(path.Replace(@"\012", "\n"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return files;
    }

    private static string? Link(string file)
    {
        try { return new FileInfo(file).LinkTarget; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string? Prefix(string environ)
    {
        try
        {
            var vars = File.ReadAllText(environ).Split('\0');
            string? Of(string name) => vars.FirstOrDefault(v => v.StartsWith(name + "=", StringComparison.Ordinal))?[(name.Length + 1)..];
            return Of("WINEPREFIX") is { Length: > 0 } prefix ? prefix
                : Of("STEAM_COMPAT_DATA_PATH") is { Length: > 0 } data ? Path.Combine(data, "pfx") : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The Wine processes that run one of these executables or have one of these files loaded, the game itself
    /// before what started it.</summary>
    public static IReadOnlyList<Process> Using(IEnumerable<string> paths)
    {
        var files = paths.ToList();
        if (files.Count == 0) return [];
        var using_ = All().Where(p => files.Any(f => Uses(p, f))).ToList();
        return using_.Any(p => p.IsGame) ? using_.Where(p => p.IsGame).ToList() : using_;
    }

    internal static bool Uses(Process p, string file)
    {
        if (p.Files.Contains(file)) return true;
        // A Flatpak Steam sees its library under another path: the same file by its name and the three folders above it
        // (steamapps/common/Game/Game.exe), which no two games share.
        var parts = file.Split('/', '\\');
        if (parts.Length > 5 && "/" + string.Join('/', parts[^4..]) is var tail
            && p.Files.Any(f => f.EndsWith(tail, StringComparison.Ordinal))) return true;
        return IsExe(file) && p.Args.Where(IsExe).Any(a => SameProgram(p, a, file));
    }

    /// <summary>Whether an argument is this executable: its Linux path, its Windows one, or its bare name with the process
    /// working in that folder.</summary>
    private static bool SameProgram(Process p, string arg, string file)
    {
        var unix = Unix(arg, p.Prefix);
        if (unix is not null) return string.Equals(unix, file.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);
        return string.Equals(arg[(arg.LastIndexOfAny(['\\', '/']) + 1)..], Path.GetFileName(file), StringComparison.OrdinalIgnoreCase)
               && p.Cwd is { } cwd && Path.GetDirectoryName(file) is { } dir
               && string.Equals(cwd.TrimEnd('/'), dir.Replace('\\', '/').TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A path in a Wine command line as Linux has it: Z: is the whole disk, the other letters are links in the
    /// prefix's dosdevices. Null for one that does not say where it is.</summary>
    internal static string? Unix(string arg, string? prefix)
    {
        if (arg.StartsWith('/')) return arg;
        if (arg.StartsWith(@"\\?\", StringComparison.Ordinal) || arg.StartsWith(@"\??\", StringComparison.Ordinal)) arg = arg[4..];
        if (arg.Length < 3 || arg[1] != ':') return null;
        var rest = arg[2..].Replace('\\', '/');
        var drive = char.ToLowerInvariant(arg[0]);
        if (prefix is not null && Link(Path.Combine(prefix, "dosdevices", $"{drive}:")) is { } to)
            return Path.GetFullPath(Path.Combine(prefix, "dosdevices", to)).TrimEnd('/') + rest;
        return drive == 'z' ? rest : null;
    }

    /// <summary>Whether anything runs in this Wine prefix: its registry is in the wineserver's memory then, and what is
    /// written to the file is lost when it ends.</summary>
    public static bool InUse(string prefix)
    {
        var real = Disk.Real(prefix);
        return All().Any(p => p.Prefix is { } other && Disk.Real(other) == real);
    }
}
