// What an install cut off in the middle (the process killed, the power gone) left under a name, when the record does not say.

namespace AmdNr.Core;

public static partial class Work
{
    /// <summary>Half a DLL under a name another mod can have, where the install of <paramref name="m"/> was cut off in the
    /// middle: nobody's. Up to 1.0.4 a file was written under its own name.</summary>
    private static bool IsHalfWritten(string dir, Manifest m, string name, string? sha = null)
    {
        var path = Path.Combine(dir, name);
        return m.State != "installed" && OthersUse(name) && File.Exists(path) && !Engine.IsWholePe(path)
               && IsNeither(path, m, name, sha);
    }

    /// <summary>What an update cut off in the middle had not replaced yet, where it is up to 1.0.4 and its record does not say
    /// (<see cref="Entry.Previous"/>): this app's from before, or something put there since. It goes, with a copy of it kept.
    /// Under a name other mods have it is theirs, unless it is what this route puts there (<paramref name="kind"/>).</summary>
    private static bool IsUnsaid(string dir, Manifest m, string name, string? sha = null, Func<string, bool>? kind = null)
    {
        var path = Path.Combine(dir, name);
        return m.State != "installed" && m.Entries.All(e => e.Previous.Length == 0) && File.Exists(path)
               && (!OthersUse(name) || kind?.Invoke(path) == true) && IsNeither(path, m, name, sha);
    }

    /// <summary>A copy is worth keeping of what <see cref="IsUnsaid"/> takes out, but not of half a DLL.</summary>
    private static bool IsWorthACopy(string dir, string name) =>
        !name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || Engine.IsWholePe(Path.Combine(dir, name));

    private static bool OthersUse(string name) => IsProxyName(name) || name == DlssdName || ProxyChoicesFor(Preset.OptiScaler).Contains(name);

    /// <summary>The file asked about is the one there now, and not what was there before the install.</summary>
    private static bool IsNeither(string path, Manifest m, string name, string? sha) => Engine.HashFile(path) is var here
        && (sha is null || sha == here) && !m.Entries.Any(e => e.Name == name && e.BackupHash == here);
}
