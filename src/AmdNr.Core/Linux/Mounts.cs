// Which disk a folder is on and whether it takes writes, from /proc/mounts: a Windows disk left hibernated mounts
// read-only, and "access denied" does not say so.

namespace AmdNr.Core;

public sealed record Mount(string Point, string Type, bool ReadOnly)
{
    public bool Ntfs => Type is "ntfs" or "ntfs3" or "fuseblk" or "ntfs-3g";
}

public static class Mounts
{
    public static Mount? Of(string path)
    {
        try { return Find(File.ReadLines(Path.Combine(Host.Proc, "mounts")), path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The mount the path is under: the longest point that holds it, the last one when two share it.</summary>
    internal static Mount? Find(IEnumerable<string> lines, string path)
    {
        Mount? best = null;
        foreach (var line in lines)
        {
            if (line.Split(' ') is not [_, var raw, var type, var options, ..]) continue;
            var point = Unescape(raw);
            if (path != point && point != "/" && !path.StartsWith(point + "/", StringComparison.Ordinal)) continue;
            if (best is null || point.Length >= best.Point.Length) best = new Mount(point, type, options.Split(',').Contains("ro"));
        }
        return best;
    }

    /// <summary>A space is \040 there, and so on.</summary>
    private static string Unescape(string s) =>
        System.Text.RegularExpressions.Regex.Replace(s, @"\\([0-7]{3})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString());
}
