// One look at a game folder for its page: the detection of the executable's folder and the DLLs under it (and under an
// Unreal game's root, where Engine\Plugins keeps DLSS and Streamline), taken once off the UI thread when the page opens
// and read by every tile and the pre-flight after it. Each of them used to walk the tree and read the executables again,
// a dozen times or more per page: seconds of frozen window in a large game. Nothing is kept until the app asks
// (Remember); an install or uninstall drops it, and so does the page opening again.

using System.Collections.Concurrent;

namespace AmdNr.Core;

public static partial class Work
{
    private sealed record Look(IReadOnlyList<string> Dlls, GraphicsDetection? Detected);

    private static readonly ConcurrentDictionary<string, Look> Looks = new(StringComparer.OrdinalIgnoreCase);

    private static string LookKey(string dir) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));

    /// <summary>Takes the look at this game's folder that the page's tiles and pre-flight read from then on.</summary>
    public static void Remember(string gameDir)
    {
        var dir = ResolveSource(gameDir);
        if (dir.Length == 0 || !Directory.Exists(dir)) return;
        // A few games at most: the page open and the ones before it
        if (Looks.Count > 8) Looks.Clear();
        Looks[LookKey(dir)] = new Look(AllDlls(dir), GraphicsDetector.Detect(dir));
        if (UnrealRoot(dir) is { } root) Looks[LookKey(root)] = new Look(AllDlls(root), null);
    }

    /// <summary>Whether there is a look at this game's folder to read, or no folder to look at.</summary>
    public static bool Remembers(string gameDir) =>
        ResolveSource(gameDir) is var dir && (dir.Length == 0 || !Directory.Exists(dir) || Looks.ContainsKey(LookKey(dir)));

    /// <summary>Drops every look: the folders are about to change, or the page wants a fresh one.</summary>
    public static void Forget() => Looks.Clear();

    /// <summary>The detection of a folder, from its look when there is one.</summary>
    private static GraphicsDetection DetectedIn(string dir) =>
        dir.Length > 0 && Looks.TryGetValue(LookKey(dir), out var look) && look.Detected is { } d ? d : GraphicsDetector.Detect(dir);

    /// <summary>Every DLL under a folder, eight levels down and 20,000 at most, from its look when there is one.</summary>
    private static IReadOnlyList<string> Dlls(string dir) =>
        Looks.TryGetValue(LookKey(dir), out var look) ? look.Dlls : AllDlls(dir);

    private static IReadOnlyList<string> AllDlls(string dir)
    {
        try
        {
            return Directory.EnumerateFiles(dir, "*.dll", new EnumerationOptions
            {
                RecurseSubdirectories = true, MaxRecursionDepth = 8, IgnoreInaccessible = true,
            }).Take(20_000).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }
}
