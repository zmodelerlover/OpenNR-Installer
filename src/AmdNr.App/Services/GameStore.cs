// games.json: the folders in the list and what the person chose for each of them.

using System.Text.Json;
using System.Text.Json.Serialization;
using AmdNr.Core;

namespace AmdNr.App;

public sealed class GameEntry
{
    public required string Path { get; set; }
    public string? Name { get; set; }
    public Preset Preset { get; set; } = Preset.Dx11;

    /// <summary>Which library it came from, for the badge on the tile.</summary>
    public GamePlatform Platform { get; set; } = GamePlatform.Manual;

    /// <summary>Steam's app id, when it has one. It is what the cover art is keyed by.</summary>
    public string? AppId { get; set; }

    /// <summary>True once the person picked a route by hand. Until then the route follows what the
    /// detection says, including when a newer API database changes its mind.</summary>
    public bool PresetChosen { get; set; }

    /// <summary>The executable to read the width and the API off, when the person pointed at one.
    /// Detection picks the game's binary out of the folder, and a folder that keeps a launcher in
    /// the root and the game in Bin64 is picked wrong -- which made BeamNG.drive a 32-bit game.
    /// Null means "whatever detection finds", which is the ordinary case and stays the default.</summary>
    public string? Executable { get; set; }

    /// <summary>The add-on version this game was last installed with, or last set to by hand. It
    /// lives per game rather than per app because that is the scope it means anything in: pinning
    /// one game to an older build is a thing people do, and the rest of the library should not
    /// follow it. Unset until an install lands or the menu is touched, and a version that is no
    /// longer published quietly falls back to the newest offered.</summary>
    public string? AddonVersion { get; set; }

    /// <summary>The same, for the OptiScaler route: the OptiScaler version this game was last
    /// installed with or set to. Separate from AddonVersion because the two number differently and
    /// a game can move between the routes.</summary>
    public string? OptiScalerVersion { get; set; }

    /// <summary>The danielblnc runtime version picked for this game ("0.4.3"), or null for the one the add-on or
    /// OptiScaler version pins, the newest. One the version chosen does not run is left aside.</summary>
    public string? DanielRuntime { get; set; }

    /// <summary>Which danielblnc runtime this game's install takes: the original SHA-256 of a build the
    /// person supplies (payload.json's user_runtimes), or empty for the download. Null until they pick,
    /// and then it follows the folder, like the mochizuki files do: the build an install put in, or his own
    /// version.dll -- which keeps an update on the build -- or else a build this machine kept a copy of,
    /// preselected, and the download everywhere else.</summary>
    public string? UserRuntime { get; set; }

    /// <summary>WrongGPU ticked (true) or unticked (false) for this game on the OptiScaler route; null until then, and
    /// then it follows the folder, like the mochizuki files do.</summary>
    public bool? WrongGpu { get; set; }

    /// <summary>WrongGPU's Ray Reconstruction ticked or unticked for this game, in place of OpenRR; null until then, and
    /// then it follows the folder.</summary>
    public bool? WrongGpuRr { get; set; }

    /// <summary>danielblnc's DLSS-FG for a game without its own ticked or unticked, as <see cref="WrongGpu"/>.</summary>
    public bool? HostFg { get; set; }

    /// <summary>OpenRR ticked or unticked for this game; null until then, which is ticked, as [OpenNR-RR] is on by default.</summary>
    public bool? OpenRr { get; set; }

    /// <summary>The OpenRR version picked for this game; null is the one the OptiScaler version chosen carries.</summary>
    public string? OpenRrVersion { get; set; }

    /// <summary>OpenSR and OpenFG ticked or unticked for this game; null until then, which is off.</summary>
    public bool? OpenSr { get; set; }
    public bool? OpenFg { get; set; }

    /// <summary>OpenSR's preset picked for this game (K, L or M); null is K.</summary>
    public string? OpenSrPreset { get; set; }

    /// <summary>OpenFG from the game's upscaler at this many frames out per real one (2 to 6); null is the game's own
    /// DLSS Frame Generation.</summary>
    public int? OpenFgMultiplier { get; set; }

    /// <summary>The answer to handing the ReShade beside the game to OptiScaler as ReShade64.dll; null until asked.</summary>
    public bool? MoveReShade { get; set; }

    /// <summary>REFramework ticked or unticked for this game; null until then, which follows the folder and the list.</summary>
    public bool? ReFramework { get; set; }

    /// <summary>mochizuki's RX 7000 network ticked or unticked for this game on an RX 7000 card; null until then, and
    /// then it follows the folder, like WrongGPU.</summary>
    public bool? MochizukiRdna3 { get; set; }

    /// <summary>mochizuki's RX 6000 network ticked or unticked for this game on an RX 6000 card, as <see cref="MochizukiRdna3"/>.</summary>
    public bool? MochizukiRdna2 { get; set; }

    /// <summary>HexNeural (Emion's RX 6000 runtime) ticked or unticked for this game on an RX 6000 graphics card; null until
    /// then, and then it follows the folder.</summary>
    public bool? HexNeural { get; set; }

    /// <summary>NR runtimes left out of this game's OptiScaler install ("lmxxf", "mochizuki", "daniel"): neither
    /// downloaded nor installed. Null is none.</summary>
    public List<string>? SkippedRuntimes { get; set; }

    /// <summary>The name the person gave the game in this app. Null keeps the launcher's, or the folder's.
    /// Kept apart from <see cref="Name"/> so going back to the original is always possible.</summary>
    public string? CustomName { get; set; }

    /// <summary>A picture the person chose for the tile, copied into this app's cache so it survives the
    /// original being moved. Null is the cover found online.</summary>
    public string? CustomCover { get; set; }

    /// <summary>The same for the wide banner over the game's page in the list view.</summary>
    public string? CustomHero { get; set; }

    /// <summary>Update this game by itself when the app opens and a newer build is out. Off until the person
    /// turns it on: an update replaces files in a game folder, and that is theirs to allow.</summary>
    public bool AutoUpdate { get; set; }

    /// <summary>When the game was last started from this app. A game started from its launcher is seen by
    /// the logs it leaves instead (GameCard.LastPlayed).</summary>
    public DateTime? LastPlayed { get; set; }

    /// <summary>When the game came into the list, for sorting by it. Null for games added before this was kept.</summary>
    public DateTime? Added { get; set; }

    /// <summary>Pinned by the person: shown first in the library, and on its own under the Favourites filter.</summary>
    public bool Favorite { get; set; }

    /// <summary>The anti-cheat warning on the sheet set aside for this game (GameSheet.AntiCheat.cs): the person knows,
    /// and the sheet stops saying it.</summary>
    public bool AntiCheatIgnored { get; set; }

    [JsonIgnore]
    public string Display => CustomName ?? Name ?? System.IO.Path.GetFileName(Path.TrimEnd('\\', '/')) ?? Path;

    /// <summary>The name to look the game up by, online and in the API database: a rename usually says what
    /// the game is better than a folder called bin64 did.</summary>
    [JsonIgnore]
    public string? LookupName => CustomName ?? Name;

    public static GameEntry From(ScannedGame game) => new()
    {
        Path = game.InstallPath,
        Name = game.Name,
        Platform = game.Platform,
        AppId = game.AppId,
        Preset = GameScanner.GuessPreset(game.InstallPath),
    };
}

/// <summary>games.json. Written whole every time -- it is a list of folders, not a database.</summary>
public static class GameStore
{
    /// <summary>Where the last Load moved a list it could not read; null when it read one, or there
    /// was none.</summary>
    public static string? SetAside { get; private set; }

    /// <summary>Set when the list is there and could not be read at all: nothing is saved over it for
    /// the rest of the session, because what would be saved is a list that starts from nothing.</summary>
    private static bool _keepOff;

    public static List<GameEntry> Load()
    {
        var file = AppPaths.GamesFile;
        try
        {
            return File.Exists(file)
                ? JsonSerializer.Deserialize(File.ReadAllText(file), AppJson.Default.ListGameEntry) ?? []
                : [];
        }
        catch (JsonException)
        {
            // A hand edit, a power cut in the middle of a save, a list written by a newer version with
            // a route this one does not know. It was read as no games at all and then saved over --
            // by the scan an empty list starts on its own -- and every folder added by hand and every
            // route chosen went with it. Moved aside instead, where whoever can read it still can.
            SetAside = $"{file}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            try { File.Move(file, SetAside); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _keepOff = true; }
            return [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _keepOff = true;
            return [];
        }
    }

    /// <summary>Written to a temporary file and moved over the old one, so a crash or a full disk in
    /// the middle leaves the previous list rather than half of one -- which reads back as no games
    /// at all. Flushed before the move, or a power cut can land the rename ahead of the bytes.</summary>
    public static void Save(IEnumerable<GameEntry> games)
    {
        if (_keepOff) return;
        var temp = AppPaths.GamesFile + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, games.ToList(), AppJson.Default.ListGameEntry);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, AppPaths.GamesFile, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Losing the list is an annoyance, not a reason to take the window down mid-install.
        }
    }
}
