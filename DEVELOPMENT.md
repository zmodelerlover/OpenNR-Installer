# Developing the OpenNR Installer

For someone who wants to continue this code. [BUILDING.md](BUILDING.md) says how to compile it and [RELEASING.md](RELEASING.md) how to publish
it.

## What it is

A C# program (.NET, Avalonia) for Windows and Linux. It finds the games on the PC, downloads the files of OpenNR, puts them in a game's folder, and takes
them out again. It contains none of the files: `payload.json` says where each one is and what its SHA-256 must be.

## Where things are

| Path | What |
|---|---|
| `src\AmdNr.Core\` | everything that is not the window. It can be tested alone |
| `...\Detection\` | which API a game uses, its width (32 or 64 bits), its upscaler, known quirks |
| `...\Library\` | the list of games, anti-cheat check, reading the logs of the last session |
| `...\Routes\` | what an install does. `Work.OptiScaler*.cs` is the main route, `Work.ReShade*.cs` and `Work.X86.cs` the ReShade one. Each extra (OpenRR, OpenSR and OpenFG, HexNeural, REFramework...) has its own `Work.*.cs` |
| `...\Engine\` | the safe copy of files: journal, backup, undo, uninstall |
| `...\Payload\` | reads `payload.json`, downloads, checks hashes, updates the program itself |
| `...\Linux\` | Proton prefixes, launchers, Wine registry, self-test |
| `...\NrLive\` | the NRLive page's logic |
| `src\AmdNr.App\` | the window. `Sheet\` is the page of one game, `Library\` the list, `Shell\` the main window and the first-run setup |
| `src\AmdNr.App\Languages\` | the texts, one file for each language, plus folders for newer parts |
| `payload\` | `payload.json`, `api-db.json` and their documentation. Both are put inside the program at build time |
| `tools\` | build checks (`gate.ps1`), packages, `pin-*.ps1` for the payload, publishing, `ApiDbBuilder`, `uishot` |
| `tests\` | the unit tests |

## How an install works

1. `Detection` looks at the folder and proposes a route. The player can choose another.
2. The pre-flight (`Work.*.Preflight.cs`, `*.Checks.cs`) lists what would go wrong: game open, other mods, missing files, anti-cheat.
3. `PayloadCache` downloads what is missing and checks size and SHA-256. The cache is kept by version.
4. `Transaction` writes a journal, backs up what it will replace, and copies. If something fails, it puts everything back.
5. A manifest in the game's folder records each file with its hash. The uninstall reads it: it removes only what is ours and unchanged, and
   gives the originals back.

`Transaction` and `Manifest` protect people's games. Change them only with tests, including the case where the power goes off in the
middle.

## Common changes

**A new version of a part** needs no code. Change `payload.json` with the matching `tools\pin-*.ps1`. Never write a hash by hand.

**A new component.** Add it to `payload.json`, a `PayloadManifest.<name>.cs` that reads it, a `Work.<name>.cs` that installs it, and its option
in `Sheet\`. Older installers read the same `payload.json`: a new key must not break them, so test the old program with the new list.

**A game that is not detected right.** The list of APIs is `api-db.json`, made by `tools\ApiDbBuilder` from PCGamingWiki and the OptiScaler
wiki. Special cases go in `GameQuirks.cs`.

**A text.** Add the key to `Strings.en.axaml` and to the other languages. Sentences for errors say what happened and what to do.

**A page.** Render it with `tools\uishot`, which draws every page without opening a window, in a temporary `AMDNR_HOME`.

## Rules

- **Set `AMDNR_HOME` to an empty folder when you develop.** Without it you use your real settings and your real games.
- Source files have at most 500 lines. The older ones above that are in `tools\line-limit-allow.json` and may only shrink.
- The published program is trimmed and JSON reflection is off. Something can work in Debug and fail there, so run `gate.ps1`, which publishes
  too.
- Never write in a game's folder outside `Engine`.
- The installer does not choose a runtime by the card and has no profile for each game. That was a decision: the player chooses.
- No DLL of NVIDIA is hosted by the project. The list points to NVIDIA's own GitHub.
- On Linux paths differ by upper and lower case. Use `Disk.cs`.

## Testing

`powershell -ExecutionPolicy Bypass -File tools\gate.ps1 -Ui` runs everything: build, unit tests, line limit, the trimmed build, all
pages, and complete flows (install, change of route, update, uninstall) with fake games.

On Linux, `OpenNR-Installer --self-test` checks the disk, the network and the update.

After that, install and uninstall in one real game and compare the folder with a copy made before.
