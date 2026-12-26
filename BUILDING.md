# Building the OpenNR Installer

## What you need

- Windows
- .NET SDK 10.0.405 or a newer 10.0 (`global.json` asks for it)
- PowerShell 7 for the Linux version and the signing script
- Internet, for the NuGet packages (nuget.org only)

## Build and test

```powershell
dotnet test tests\AmdNr.Core.Tests -c Release
powershell -ExecutionPolicy Bypass -File tools\gate.ps1 -Ui
```

`gate.ps1` builds, runs the tests, checks the size of the source files, and with `-Ui` draws every page without opening a
window.

**If you run the app or `tools\uishot` while you develop, set `AMDNR_HOME` to an empty folder first.** Without it the app uses
your real settings and your real list of installed games. `gate.ps1` already does this.

```powershell
$env:AMDNR_HOME = "$env:TEMP\opennr-test"
```

## The files for a release

```powershell
dotnet publish src\AmdNr.App\AmdNr.App.csproj -c Release -r win-x64 -o publish-win
pwsh tools\pack-linux.ps1 -Out publish-linux
```

The first line makes `OpenNR-Installer.exe`. The second makes `OpenNR-Installer-linux-x64` and `OpenNR-Installer-linux.tar.gz`;
always give it a new folder. On a Linux machine or in WSL, test it with:

```
./OpenNR-Installer --self-test
```

The version is `<Version>` in `src\AmdNr.App\AmdNr.App.csproj`.

`payload\payload.json` (the list of files to download) and `payload\api-db.json` (what is known about each game) are put
inside the program when it is built. Have the final ones in place before you build. To publish, see `RELEASING.md`.
