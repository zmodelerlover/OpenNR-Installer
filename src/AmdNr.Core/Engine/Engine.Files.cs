// Where a write may go and whether it can: reparse points, the BasePath redirect, a folder that is
// read-only or held open, and the one rename that has to reach the disk before anything else.

using System.Runtime.InteropServices;
using System.Text;

namespace AmdNr.Core;

public static partial class Engine
{
    // -- Paths ---------------------------------------------------------------------------------

    /// <summary>Walk every prefix of the path and refuse links. A link anywhere in the chain could
    /// put a write outside the directory the user chose, so this is checked before each write, not
    /// once.</summary>
    public static void SafePath(string p)
    {
        var absolute = Absolute(p);
        var walk = string.Empty;
        foreach (var part in Components(absolute))
        {
            walk = walk.Length == 0 ? part : Path.Combine(walk, part);
            FileAttributes attributes;
            try { attributes = File.GetAttributes(walk); }
            catch { continue; } // Does not exist yet: nothing to impersonate.
            Require(!IsLink(attributes.HasFlag(FileAttributes.Directory) ? new DirectoryInfo(walk) : new FileInfo(walk)),
                Host.Linux ? $"{walk} is a symbolic link, and nothing is written or removed through one. Put the real file or folder there."
                    : $"Reparse path refused: {walk}");
        }
    }

    /// <summary>A symlink or a junction: a path that leads somewhere else. Not every reparse point
    /// is one -- OneDrive marks its own folders that way, as cloud placeholders that lead nowhere --
    /// and refusing the flag refused every game kept in Documents or on the desktop. One whose
    /// target cannot be read is taken for a link: refusing is the safe way to be wrong here.</summary>
    public static bool IsLink(FileSystemInfo info)
    {
        try { return info.Attributes.HasFlag(FileAttributes.ReparsePoint) && info.LinkTarget is not null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>Root (C:\, \\server\share) first, then one entry per level.</summary>
    private static IEnumerable<string> Components(string absolute)
    {
        var root = Path.GetPathRoot(absolute) ?? string.Empty;
        if (root.Length > 0) yield return root;
        var rest = absolute[root.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var part in rest)
            if (part.Length > 0) yield return part;
    }

    internal static string Absolute(string p) =>
        Path.IsPathFullyQualified(p) ? p : Path.GetFullPath(p);

    /// <summary>The std::filesystem::weakly_canonical of the original: absolute, with '.' and '..'
    /// resolved textually and no trailing separator, whether or not the path exists.
    ///
    /// Deviation from the Rust, deliberately: that one called canonicalize(), which also folds the
    /// on-disk casing. Here comparisons use OrdinalIgnoreCase instead (see <see cref="IsInside"/>),
    /// which is what the filesystem itself does on Windows, so the fold buys nothing.</summary>
    public static string WeaklyCanonical(string p)
    {
        var full = Disk.Real(Path.GetFullPath(Absolute(p)));
        return full.Length > 3 ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
    }

    /// <summary>How paths compare: as the disk does.</summary>
    internal static StringComparison PathCase => Host.Linux ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>Component-aware containment: C:\game must not contain C:\gameX.</summary>
    public static bool IsInside(string root, string candidate)
    {
        var r = root.TrimEnd(Path.DirectorySeparatorChar);
        return candidate.Length > r.Length
               && candidate.StartsWith(r, PathCase)
               && (candidate[r.Length] == Path.DirectorySeparatorChar
                   || candidate[r.Length] == Path.AltDirectorySeparatorChar);
    }

    public static bool SamePath(string a, string b) =>
        string.Equals(a.TrimEnd(Path.DirectorySeparatorChar), b.TrimEnd(Path.DirectorySeparatorChar),
            PathCase);

    /// <summary>Where the add-on actually goes. ReShade's [INSTALL] BasePath is honoured, but only
    /// when it resolves inside the selected game directory -- Half-Life 2 loads its proxy from bin,
    /// and a BasePath pointing anywhere else is an escape, not a layout.</summary>
    public static string InstallDirectory(string target)
    {
        // Either end of the pointer works: an executable, whose folder is the root, or the folder
        // itself. The x86 side has always named an executable because it needs the PE header; the
        // x64 side has always named a folder. Accepting both is what lets one screen serve both.
        var absoluteTarget = Absolute(target);
        var root = Directory.Exists(absoluteTarget)
            ? WeaklyCanonical(absoluteTarget)
            : WeaklyCanonical(Path.GetDirectoryName(absoluteTarget) is { Length: > 0 } parent ? parent : ".");

        SafePath(root);
        var redirect = Path.Combine(root, "ReShade.ini");
        SafePath(redirect);
        if (!File.Exists(redirect)) return root;

        var text = Encoding.UTF8.GetString(Read(redirect));
        var configured = Trim(GetIni(text, "INSTALL", "BasePath"));
        if (configured.Length == 0) return root;

        var candidate = WeaklyCanonical(Path.IsPathFullyQualified(configured)
            ? configured
            : Path.Combine(root, configured));
        SafePath(candidate);

        Require(IsInside(root, candidate) && !SamePath(root, candidate),
            "ReShade BasePath must stay inside the selected game directory");
        Require(Directory.Exists(candidate), "ReShade BasePath is not an existing directory");
        return candidate;
    }

    // -- Environment ---------------------------------------------------------------------------

    /// <summary>Can this folder be written to at all? Program Files without elevation is the usual
    /// answer.</summary>
    public static bool FolderIsWritable(string dir)
    {
        var probe = Path.Combine(dir, ".amd-nr-installer-write-probe");
        try
        {
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Why a folder that does not take writes does not, and what to do about it.</summary>
    public static string CannotWrite(string dir) => !Host.Linux
        ? "That folder cannot be written to. It is either read-only or somewhere that needs "
          + "administrator rights -- run this installer as administrator, or move the game."
        : Mounts.Of(Disk.Real(dir)) is { ReadOnly: true } mount
            ? $"{mount.Point} is mounted read-only, so nothing can be installed there."
              + (mount.Ntfs ? " Linux does that to a Windows disk that was not shut down fully: turn Fast Startup off in Windows, "
                              + "restart it from there, and mount the disk again." : "")
            : "That folder cannot be written to: it belongs to another user or is marked read-only. Give your user write "
              + "permission on it, or move the game to a folder of yours. Do not run this app as root.";

    /// <summary>A file that exists but cannot be opened for writing is held by something -- on
    /// Windows that is nearly always the game still running, which is the single most common way
    /// an install fails.</summary>
    public static bool IsLocked(string path)
    {
        if (!File.Exists(path)) return false;
        // Linux lets an open file be replaced: what matters is a game that has it loaded.
        if (Host.Linux) return LinuxProcesses.Using([path]).Count > 0;
        try
        {
            // Read-only is a flag on the file, not a program holding it -- an old CD install marks
            // everything that way -- and it read as "close the game" for ever. The write clears it.
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly)) return false;
            using var _ = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None);
            return false;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>Free bytes available to this user, quota included. Asked of the folder itself, which
    /// is what a network share and a volume mounted in a folder need: DriveInfo only takes a drive
    /// letter, threw on a share, and the room checks then said nothing at all.</summary>
    public static ulong? FreeBytes(string dir)
    {
        try
        {
            var folder = Absolute(dir);
            while (!Directory.Exists(folder) && Path.GetDirectoryName(folder) is { } parent) folder = parent;
            // There DriveInfo takes any folder and asks the disk it is on.
            if (!OperatingSystem.IsWindows()) return (ulong)new DriveInfo(folder).AvailableFreeSpace;
            return GetDiskFreeSpaceExW(folder.EndsWith('\\') ? folder : folder + '\\', out var available, out _, out _)
                ? available
                : null;
        }
        catch
        {
            return null;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceExW(string directory, out ulong available, out ulong total, out ulong free);

    /// <summary>Same file, same bytes? Only the length is compared, which is what keeps the guard
    /// cheap.</summary>
    public static ulong? SizeOf(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? (ulong)info.Length : null;
        }
        catch
        {
            return null;
        }
    }

    // -- Commit --------------------------------------------------------------------------------

    // DllImport rather than LibraryImport, like every P/Invoke in this assembly: the generated
    // marshalling needs AllowUnsafeBlocks on the whole of it.
    [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileExW(string from, string to, uint flags);

    private const uint MoveFileReplaceExisting = 0x1;
    private const uint MoveFileWriteThrough = 0x8;
    private const int AccessDenied = 5, SharingViolation = 32;

    /// <summary>File.Move(overwrite: true) would do the replace, but not the write-through: the
    /// journal only means anything if it is on the disk before the writes it describes.</summary>
    internal static void CommitRename(string from, string to)
    {
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                using (var file = new FileStream(from, FileMode.Open, FileAccess.ReadWrite)) file.Flush(flushToDisk: true);
                File.Move(from, to, overwrite: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new InstallException($"Manifest commit failed: {e.Message}");
            }
            return;
        }
        // Somebody reading the old one or the new one at this moment (an antivirus, a backup) is done in no time, and
        // giving up on it rolled a whole install back.
        for (var tries = 0; !MoveFileExW(Long(from), Long(to), MoveFileReplaceExisting | MoveFileWriteThrough); tries++)
        {
            Require(tries < 10 && Marshal.GetLastPInvokeError() is AccessDenied or SharingViolation,
                $"Manifest commit failed: {Marshal.GetLastPInvokeErrorMessage()}");
            Thread.Sleep(100);
        }
    }

    /// <summary>The \\?\ form, which Win32 takes at any length whatever the machine's settings. .NET
    /// adds it to its own calls; a P/Invoke gets the path as given, and past 260 characters the
    /// rename failed with no reason, on a machine that had not turned long paths on.</summary>
    private static string Long(string path)
    {
        var full = Path.GetFullPath(path);
        return full.StartsWith(@"\\?\", StringComparison.Ordinal) ? full
            : full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full[2..]
            : @"\\?\" + full;
    }

    public static void MakeParent(string p)
    {
        var parent = Path.GetDirectoryName(p);
        if (string.IsNullOrEmpty(parent)) return;
        try { Directory.CreateDirectory(parent); }
        catch (Exception e) { throw new InstallException($"Cannot create {parent}: {e.Message}"); }
    }
}
