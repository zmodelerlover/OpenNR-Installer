// Where the games are on Linux: Steam in each way it is installed (the distro's package, Flatpak, Snap) with every
// library it knows, Heroic (Epic, GOG, Amazon and games added by hand), Lutris and Bottles. Each game comes with the
// Wine prefix it runs in when the launcher says, which is where Proton's registry and DLLs are.

using System.Text.Json;

namespace AmdNr.Core;

public enum LinuxLauncher { None, Steam, Heroic, Lutris, Bottles }

/// <param name="Prefix">The Wine prefix, the folder with drive_c and user.reg in it; null when the launcher does not say
/// or the game was never started.</param>
/// <param name="Id">How the launcher names the game, to start it.</param>
public sealed record LinuxGame(ScannedGame Game, LinuxLauncher Launcher, string? Prefix, string? Id = null);

public static class LinuxGames
{
    private static string InHome(string relative) => Path.Combine([Host.Home, .. relative.Split('/')]);

    /// <summary>Every place Steam keeps its own folder, each once however many links lead to it.</summary>
    public static IReadOnlyList<string> SteamRoots() =>
        new[]
            {
                ".steam/steam", ".steam/root", ".local/share/Steam", ".steam/debian-installation",
                ".var/app/com.valvesoftware.Steam/.local/share/Steam", ".var/app/com.valvesoftware.Steam/data/Steam",
                "snap/steam/common/.local/share/Steam", "snap/steam/common/.steam/steam",
            }
            .Select(InHome).Where(p => Directory.Exists(Path.Combine(p, "steamapps")))
            .Select(Disk.Real).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Every game of every launcher, with its folder as it really is on disk. A launcher whose files are in a
    /// shape this does not know costs its own games only.</summary>
    public static IReadOnlyList<LinuxGame> All()
    {
        var found = new List<LinuxGame>();
        foreach (var source in new Func<IEnumerable<LinuxGame>>[] { Steam, Heroic, Lutris, Bottles })
        {
            try { found.AddRange(source().Select(g => g with { Game = g.Game with { InstallPath = Disk.Real(g.Game.InstallPath) } })); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException
                                          or ArgumentException or FormatException or System.Text.RegularExpressions.RegexMatchTimeoutException) { }
        }
        return found;
    }

    /// <summary>The launcher's game this folder belongs to: the deepest one that holds it. A folder no launcher names but
    /// that is inside a Wine prefix (.../drive_c/Games/Game) still has that prefix.</summary>
    public static LinuxGame? For(string folder)
    {
        var real = Disk.Real(folder);
        return All().Where(g => Engine.SamePath(g.Game.InstallPath, real) || Engine.IsInside(g.Game.InstallPath, real))
            .OrderByDescending(g => g.Game.InstallPath.Length).FirstOrDefault() ?? InPrefix(real);
    }

    private static LinuxGame? InPrefix(string folder)
    {
        for (var at = folder; at is not null; at = Path.GetDirectoryName(at))
            if (Path.GetFileName(at) == "drive_c" && Path.GetDirectoryName(at) is { } prefix && HasRegistry(prefix))
                return new LinuxGame(new ScannedGame(Path.GetFileName(folder), folder, GamePlatform.Manual), LinuxLauncher.None, prefix);
        return null;
    }

    // -- Steam -------------------------------------------------------------------------------------------------------

    private static IEnumerable<LinuxGame> Steam()
    {
        var roots = SteamRoots();
        foreach (var root in roots)
            foreach (var game in GameScanner.Steam(root))
            {
                // The prefix is beside the game, in its library; Steam puts it in its own when that disk cannot hold one.
                var library = Path.GetDirectoryName(Path.GetDirectoryName(game.InstallPath))!;
                var prefix = new[] { library }.Concat(roots.Select(r => Path.Combine(r, "steamapps")))
                    .Select(s => Path.Combine(s, "compatdata", game.AppId ?? "?", "pfx")).FirstOrDefault(HasRegistry);
                yield return new LinuxGame(game, LinuxLauncher.Steam, prefix, game.AppId);
            }
    }

    private static bool HasRegistry(string prefix) => File.Exists(Path.Combine(prefix, "user.reg"));

    /// <summary>The prefix folder a launcher names: itself under Wine, its pfx under Proton.</summary>
    private static string? Prefix(string? folder) =>
        string.IsNullOrWhiteSpace(folder) ? null : new[] { Path.Combine(folder, "pfx"), folder }.FirstOrDefault(HasRegistry);

    // -- Heroic ------------------------------------------------------------------------------------------------------

    private static IEnumerable<LinuxGame> Heroic()
    {
        foreach (var root in new[] { ".config/heroic", ".var/app/com.heroicgameslauncher.hgl/config/heroic" }.Select(InHome))
        {
            if (!Directory.Exists(root)) continue;
            LinuxGame? Game(string? name, string? path, GamePlatform platform, string id, string store) =>
                string.IsNullOrEmpty(path) || !Directory.Exists(path) ? null
                    : new LinuxGame(new ScannedGame(name is { Length: > 0 } ? name : Path.GetFileName(path.TrimEnd('/')), path, platform),
                        LinuxLauncher.Heroic, HeroicPrefix(root, id), $"{store}/{id}");

            // Epic, through legendary: { "AppName": { "title", "install_path" } }, in Heroic's folder or legendary's own.
            foreach (var file in new[] { Path.Combine(root, "legendaryConfig", "legendary", "installed.json"), InHome(".config/legendary/installed.json") })
                if (Json(file) is { ValueKind: JsonValueKind.Object } epic)
                    foreach (var app in epic.EnumerateObject())
                        if (app.Value.ValueKind == JsonValueKind.Object && Text(app.Value, "is_dlc") != "true"
                            && Game(Text(app.Value, "title"), Text(app.Value, "install_path"), GamePlatform.Epic, app.Name, "legendary") is { } game)
                            yield return game;

            var gog = Titles(Path.Combine(root, "store_cache", "gog_library.json"), Path.Combine(root, "gog_store", "library.json"));
            foreach (var app in List(Json(Path.Combine(root, "gog_store", "installed.json")), "installed"))
                if (Text(app, "appName") is { } id && Text(app, "platform") != "linux"
                    && Game(gog.GetValueOrDefault(id), Text(app, "install_path"), GamePlatform.Gog, id, "gog") is { } game)
                    yield return game;

            var amazon = Titles(Path.Combine(root, "store_cache", "nile_library.json"), Path.Combine(root, "nile_config", "nile", "library.json"));
            foreach (var app in List(Json(Path.Combine(root, "nile_config", "nile", "installed.json")), "installed"))
                if (Text(app, "id") is { } id && Game(amazon.GetValueOrDefault(id), Text(app, "path"), GamePlatform.Manual, id, "nile") is { } game)
                    yield return game;

            foreach (var app in List(Json(Path.Combine(root, "sideload_apps", "library.json")), "games"))
                if (Text(app, "app_name") is { } id && app.TryGetProperty("install", out var install)
                    && Text(install, "platform") is not "linux" and not "Browser" && Text(install, "executable") is { } exe
                    && Game(Text(app, "title"), RootOf(exe), GamePlatform.Manual, id, "sideload") is { } game)
                    yield return game;
        }
    }

    /// <summary>GamesConfig/&lt;app&gt;.json: { "&lt;app&gt;": { "winePrefix": ... } }, or the default one in config.json.</summary>
    private static string? HeroicPrefix(string root, string id)
    {
        string? In(string file, string key) =>
            Json(file) is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(key, out var settings) ? Text(settings, "winePrefix") : null;
        return Prefix(In(Path.Combine(root, "GamesConfig", id + ".json"), id) ?? In(Path.Combine(root, "config.json"), "defaultSettings"));
    }

    private static Dictionary<string, string> Titles(params string[] files)
    {
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files)
            if (Json(file) is { } json)
                foreach (var app in List(json, "games").Concat(List(json, "library")))
                    if ((Text(app, "app_name") ?? Text(app, "id")) is { } id
                        && (Text(app, "title") ?? (app.TryGetProperty("product", out var p) ? Text(p, "title") : null)) is { } title)
                        titles.TryAdd(id, title);
        return titles;
    }

    private static JsonElement? Json(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            return doc.RootElement.Clone();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>The list itself, or the one under a name.</summary>
    private static IEnumerable<JsonElement> List(JsonElement? json, string name) =>
        (json switch
        {
            { ValueKind: JsonValueKind.Array } a => a.EnumerateArray(),
            { ValueKind: JsonValueKind.Object } o when o.TryGetProperty(name, out var l) && l.ValueKind == JsonValueKind.Array => l.EnumerateArray(),
            _ => default(JsonElement.ArrayEnumerator),
        }).Where(e => e.ValueKind == JsonValueKind.Object);

    private static string? Text(JsonElement o, string key) =>
        o.ValueKind != JsonValueKind.Object || !o.TryGetProperty(key, out var v) ? null
        : v.ValueKind == JsonValueKind.String ? v.GetString() : v.ValueKind is JsonValueKind.True ? "true" : null;

    // -- Lutris and Bottles -----------------------------------------------------------------------------------------

    /// <summary>A file per game, "slug-1700000000.yml", with game: exe and prefix. The name is in a database this does not
    /// read, so it comes from the slug.</summary>
    private static IEnumerable<LinuxGame> Lutris()
    {
        foreach (var folder in new[]
                 {
                     ".config/lutris/games", ".local/share/lutris/games", ".var/app/net.lutris.Lutris/config/lutris/games",
                     ".var/app/net.lutris.Lutris/data/lutris/games",
                 }.Select(InHome).Where(Directory.Exists))
            foreach (var file in Directory.EnumerateFiles(folder, "*.yml"))
            {
                var game = Yaml.Parse(File.ReadAllText(file))["game"];
                var prefix = game?["prefix"]?.Value;
                if (game?["exe"]?.Value is not { Length: > 0 } exe || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (!exe.StartsWith('/') && prefix is not null) exe = Path.Combine(prefix, exe);
                if (!File.Exists(exe) || RootOf(exe) is not { } root) continue;
                var slug = System.Text.RegularExpressions.Regex.Replace(Path.GetFileNameWithoutExtension(file), @"-\d{6,}$", "");
                var name = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(slug.Replace('-', ' '));
                yield return new LinuxGame(new ScannedGame(name, root, GamePlatform.Manual), LinuxLauncher.Lutris, Prefix(prefix), slug);
            }
    }

    /// <summary>A bottle is a prefix with a bottle.yml in it, whose External_Programs name an executable each.</summary>
    private static IEnumerable<LinuxGame> Bottles()
    {
        foreach (var folder in new[] { ".local/share/bottles/bottles", ".var/app/com.usebottles.bottles/data/bottles/bottles" }
                     .Select(InHome).Where(Directory.Exists))
            foreach (var bottle in Directory.EnumerateDirectories(folder))
            {
                var file = Path.Combine(bottle, "bottle.yml");
                if (!File.Exists(file) || Yaml.Parse(File.ReadAllText(file))["External_Programs"] is not { } programs) continue;
                foreach (var program in programs.Children.Values)
                {
                    if (program["path"]?.Value is not { Length: > 0 } path || program["removed"]?.Value == "true") continue;
                    var exe = LinuxProcesses.Unix(path, bottle) is { } unix && File.Exists(unix) ? unix : Drive(path, bottle);
                    if (exe is null || !File.Exists(exe) || RootOf(exe) is not { } root) continue;
                    yield return new LinuxGame(new ScannedGame(program["name"]?.Value ?? Path.GetFileName(root), root, GamePlatform.Manual),
                        LinuxLauncher.Bottles, Prefix(bottle), $"{Path.GetFileName(bottle)}/{program["name"]?.Value}");
                }
            }
    }

    private static string? Drive(string path, string prefix) =>
        path.StartsWith("C:", StringComparison.OrdinalIgnoreCase) ? Disk.At(Path.Combine(prefix, "drive_c"), path[2..]) : null;

    /// <summary>Folders an engine puts its executable in, below the game's own.</summary>
    private static readonly HashSet<string> Inner = new(StringComparer.OrdinalIgnoreCase)
        { "bin", "bin64", "bin_x64", "x64", "binaries", "win64", "win32", "win_x64", "x64_dx12", "retail", "system" };

    /// <summary>The game's folder for a launcher that only knows its executable: above bin\x64 and the like, and above the
    /// project of an Unreal game (Game/Project/Binaries/Win64).</summary>
    internal static string? RootOf(string exe)
    {
        var dir = Path.GetDirectoryName(exe);
        var unreal = false;
        while (dir is not null && Inner.Contains(Path.GetFileName(dir)))
        {
            unreal = Path.GetFileName(dir).Equals("Binaries", StringComparison.OrdinalIgnoreCase);
            dir = Path.GetDirectoryName(dir);
        }
        if (unreal && dir is not null && Path.GetDirectoryName(dir) is { } above && Directory.Exists(Disk.At(above, "Engine"))) dir = above;
        return string.IsNullOrEmpty(dir) ? null : dir;
    }
}
