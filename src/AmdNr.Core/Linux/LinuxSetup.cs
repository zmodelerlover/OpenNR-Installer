// What a game needs besides the files for Wine to load OptiScaler, done after an install and taken back by an uninstall.
//
// Wine prefers its own dxgi.dll, winmm.dll and the rest over one beside the game. What people paste into Steam,
// WINEDLLOVERRIDES="dxgi=n,b" %command%, tells it otherwise. Two things make that line unnecessary:
//   - Proton already says "dxgi=n" (and d3d9, d3d11, d3d12) for DXVK and vkd3d-proton, so a file of one of those names
//     beside the game is loaded with nothing set;
//   - for the other names the same setting is written in the game's own prefix, for its executable only
//     (WineRegistry.cs). Steam's localconfig.vdf is not touched: Steam rewrites it when it closes, syncs it to other
//     machines, and it may hold options of the person's own.
// The line stays the answer where there is no prefix to write to yet, or one this app cannot find.

using System.Text.Json;

namespace AmdNr.Core;

public enum LaunchNeed
{
    /// <summary>The prefix has the setting, or Proton loads this name by itself.</summary>
    Nothing,
    /// <summary>The line has to go in the launcher's options.</summary>
    Line,
}

/// <param name="Line">What goes in the launch options, whether it is needed or not.</param>
/// <param name="Value">The same as the value of WINEDLLOVERRIDES, which is how Heroic and Lutris take it.</param>
/// <param name="Problem">Why the prefix was not set, when that is worth saying.</param>
public sealed record LaunchSetup(LaunchNeed Need, string Line, string Value, LinuxLauncher Launcher, string? Problem = null);

public static class LinuxSetup
{
    /// <summary>The names Proton's own script sets to native, because DXVK and vkd3d-proton go in under them.</summary>
    private static readonly string[] ProtonsOwn = ["dxgi", "d3d8", "d3d9", "d3d10core", "d3d11", "d3d12", "d3d12core"];

    public static string ValueFor(IEnumerable<string> dlls) => string.Join(';', dlls.Select(d => $"{Stem(d)}=n,b"));
    public static string LineFor(IEnumerable<string> dlls) => $"WINEDLLOVERRIDES=\"{ValueFor(dlls)}\" %command%";

    private static string Stem(string dll) => Path.GetFileNameWithoutExtension(dll);

    /// <summary>One override this app wrote: kept in the data folder, so the uninstall takes back exactly that.</summary>
    private sealed record Written(string Folder, string Prefix, string Exe, string Dll, string? Had);

    private static string Record => Path.Combine(AppPaths.Root, "linux-overrides.json");

    /// <summary>Sets the prefix of the game installed in <paramref name="folder"/>, whose executable is
    /// <paramref name="exe"/>, to load <paramref name="dlls"/> from beside it.</summary>
    public static LaunchSetup Install(string folder, string exe, IReadOnlyList<string> dlls)
    {
        var game = LinuxGames.For(folder);
        // An earlier install under another name is done with first.
        Uninstall(folder, keep: dlls);
        string? problem = null;
        var set = false;
        if (game?.Prefix is { } prefix)
        {
            try
            {
                var name = Path.GetFileName(exe);
                foreach (var dll in dlls.Select(Stem))
                {
                    var had = WineRegistry.Change(prefix, name, dll, WineRegistry.Ours);
                    // Already ours: what was there before the first time is what stays on record.
                    if (had != WineRegistry.Ours) Save([.. Load(), new Written(Disk.Real(folder), prefix, name, dll, had)]);
                }
                set = true;
            }
            catch (InstallException e) { problem = e.Message; }
        }
        return Made(game, dlls, set, problem);
    }

    /// <summary>Steam always runs a Windows game through Proton; another launcher may use plain Wine.</summary>
    private static LaunchSetup Made(LinuxGame? game, IReadOnlyList<string> dlls, bool set, string? problem = null) =>
        new(set || game?.Launcher == LinuxLauncher.Steam && dlls.All(d => ProtonsOwn.Contains(Stem(d), StringComparer.OrdinalIgnoreCase))
                ? LaunchNeed.Nothing : LaunchNeed.Line,
            LineFor(dlls), ValueFor(dlls), game?.Launcher ?? LinuxLauncher.None, problem);

    /// <summary>Takes back what <see cref="Install"/> wrote for this folder. Returns what could not be taken back, which
    /// stays on record; left there it only makes Wine look beside the game first, where there is nothing any more.</summary>
    public static IReadOnlyList<string> Uninstall(string folder, IReadOnlyList<string>? keep = null)
    {
        var real = Disk.Real(folder);
        var problems = new List<string>();
        var left = new List<Written>();
        var all = Load();
        foreach (var w in all)
        {
            if (!Engine.SamePath(w.Folder, real) || keep?.Any(k => w.Dll.Equals(Stem(k), StringComparison.OrdinalIgnoreCase)) == true)
            {
                left.Add(w);
                continue;
            }
            if (!File.Exists(Path.Combine(w.Prefix, "user.reg"))) continue; // the prefix is gone, and the setting with it
            try
            {
                // Changed since: the person's now.
                if (Now(w.Prefix, w.Exe, w.Dll) == WineRegistry.Ours) WineRegistry.Change(w.Prefix, w.Exe, w.Dll, w.Had);
            }
            catch (InstallException e)
            {
                problems.Add(e.Message);
                left.Add(w);
            }
        }
        if (left.Count != all.Count) Save(left);
        return problems;
    }

    private static string? Now(string prefix, string exe, string dll) =>
        WineRegistry.Get(System.Text.Encoding.Latin1.GetString(Engine.Read(Path.Combine(prefix, "user.reg"))), exe, dll);

    /// <summary>What an install in this folder already has, for its page: nothing is written.</summary>
    public static LaunchSetup Look(string folder, string exe, IReadOnlyList<string> dlls)
    {
        var game = LinuxGames.For(folder);
        var set = false;
        if (game?.Prefix is { } prefix)
            try { set = dlls.All(d => Now(prefix, Path.GetFileName(exe), Stem(d))?.StartsWith('n') == true); }
            catch (InstallException) { }
        return Made(game, dlls, set);
    }

    private static List<Written> Load()
    {
        var found = new List<Written>();
        try
        {
            if (!File.Exists(Record)) return found;
            using var doc = JsonDocument.Parse(File.ReadAllText(Record));
            foreach (var e in doc.RootElement.EnumerateArray())
                found.Add(new Written(e.GetProperty("folder").GetString()!, e.GetProperty("prefix").GetString()!, e.GetProperty("exe").GetString()!,
                    e.GetProperty("dll").GetString()!, e.TryGetProperty("had", out var h) ? h.GetString() : null));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException) { }
        return found;
    }

    private static void Save(IReadOnlyCollection<Written> all)
    {
        try
        {
            if (all.Count == 0) { File.Delete(Record); return; }
            using var buffer = new MemoryStream();
            using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
            {
                json.WriteStartArray();
                foreach (var w in all)
                {
                    json.WriteStartObject();
                    json.WriteString("folder", w.Folder);
                    json.WriteString("prefix", w.Prefix);
                    json.WriteString("exe", w.Exe);
                    json.WriteString("dll", w.Dll);
                    if (w.Had is not null) json.WriteString("had", w.Had);
                    json.WriteEndObject();
                }
                json.WriteEndArray();
            }
            File.WriteAllBytes(Record + ".tmp", buffer.ToArray());
            File.Move(Record + ".tmp", Record, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* an uninstall then leaves the setting, which does nothing alone */ }
    }
}
