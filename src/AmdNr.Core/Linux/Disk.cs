// Files under names a Windows program gave them, on a disk that tells upper case from lower. Wine finds
// "Binaries\Win64\Game.EXE" whatever the case on disk, so the app has to as well: every lookup of a file that belongs
// to the game goes through here. On Windows each of these is the plain System.IO call.

using System.IO.Enumeration;

namespace AmdNr.Core;

public static class Disk
{
    /// <summary>Path.Combine, with <paramref name="relative"/>'s parts spelled as they are on disk when they are there
    /// in another case. Takes either slash.</summary>
    public static string At(string dir, string relative)
    {
        if (!Host.Linux) return Path.Combine(dir, relative);
        var exact = Path.Combine([dir, .. Parts(relative)]);
        return File.Exists(exact) || Directory.Exists(exact) ? exact : Spelled(dir, relative, Names) ?? exact;
    }

    public static bool HasFile(string dir, string relative) => File.Exists(At(dir, relative));

    private static string[] Parts(string relative) => relative.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The path on a case-sensitive disk, the exact spelling first and then any other, or null when a part is
    /// not there in any case. <paramref name="names"/> lists a folder.</summary>
    internal static string? Spelled(string dir, string relative, Func<string, IEnumerable<string>> names)
    {
        var at = dir;
        foreach (var part in Parts(relative))
        {
            var here = names(at).Where(n => string.Equals(n, part, StringComparison.OrdinalIgnoreCase)).ToList();
            if (here.Count == 0) return null;
            at = Path.Combine(at, here.Contains(part, StringComparer.Ordinal) ? part : here.Order(StringComparer.Ordinal).First());
        }
        return at;
    }

    private static IEnumerable<string> Names(string dir)
    {
        try { return Directory.EnumerateFileSystemEntries(dir).Select(e => Path.GetFileName(e)).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The files of a folder that are <paramref name="name"/> in another case and not in this one: what the game
    /// may have under DXGI.dll where an install writes dxgi.dll. Wine takes the exact name first, so both at once is two
    /// answers to one question.</summary>
    internal static IEnumerable<string> OtherSpellings(IEnumerable<string> onDisk, IEnumerable<string> names)
    {
        var ours = names.ToHashSet(StringComparer.Ordinal);
        var any = ours.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return onDisk.Where(n => any.Contains(n) && !ours.Contains(n));
    }

    /// <summary>Directory.EnumerateFiles, blind to case on Linux too ("*.exe" finds GAME.EXE), and never into a folder
    /// that is a link when it goes down: a Proton prefix has one to the whole disk.</summary>
    public static IEnumerable<string> Files(string dir, string pattern, SearchOption depth) =>
        Files(dir, pattern, new EnumerationOptions
        {
            RecurseSubdirectories = depth == SearchOption.AllDirectories, IgnoreInaccessible = false, AttributesToSkip = 0,
            MatchType = MatchType.Win32,
        });

    public static IEnumerable<string> Files(string dir, string pattern, EnumerationOptions? options = null)
    {
        if (!Host.Linux) return options is null ? Directory.EnumerateFiles(dir, pattern) : Directory.EnumerateFiles(dir, pattern, options);
        options ??= new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0 };
        return new FileSystemEnumerable<string>(dir, (ref FileSystemEntry e) => e.ToFullPath(), options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) =>
                !e.IsDirectory && FileSystemName.MatchesSimpleExpression(pattern, e.FileName, ignoreCase: true),
            ShouldRecursePredicate = (ref FileSystemEntry e) => (e.Attributes & FileAttributes.ReparsePoint) == 0,
        };
    }

    /// <summary>A path with every link in it followed: ~/.steam/steam, a library moved to another disk and linked back,
    /// Fedora Atomic's /home itself. What an install is given is the real folder, so that <see cref="Engine.SafePath"/>
    /// can go on refusing a link inside it. On Windows the path as it is.</summary>
    public static string Real(string path) =>
        Host.Linux ? Follow(path, p => new FileInfo(p).LinkTarget) : path;

    internal static string Follow(string path, Func<string, string?> target)
    {
        var full = Path.GetFullPath(path);
        for (var hops = 0; hops < 40; hops++)
        {
            var root = Path.GetPathRoot(full) ?? "/";
            var at = root;
            string? moved = null;
            var parts = full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < parts.Length; i++)
            {
                var next = Path.Combine(at, parts[i]);
                string? to;
                try { to = target(next); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { to = null; }
                if (to is not null)
                {
                    moved = Path.GetFullPath(Path.Combine([Path.Combine(at, to), .. parts[(i + 1)..]]));
                    break;
                }
                at = next;
            }
            if (moved is null) return full;
            full = moved;
        }
        return Path.GetFullPath(path); // a ring of links: whoever opens it says so
    }

    /// <summary>chmod, where there is one.</summary>
    internal static void SetMode(string path, int mode)
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, (UnixFileMode)mode);
    }

    internal static int GetMode(string path) => OperatingSystem.IsWindows() ? 0 : (int)File.GetUnixFileMode(path);

    /// <summary>The permissions of <paramref name="from"/> on <paramref name="to"/>: a file put back from its backup is
    /// what it was, the bit that lets it run included.</summary>
    internal static void CopyMode(string from, string to)
    {
        if (OperatingSystem.IsWindows()) return;
        try { File.SetUnixFileMode(to, File.GetUnixFileMode(from)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a disk without permissions (NTFS, exFAT) */ }
    }
}
