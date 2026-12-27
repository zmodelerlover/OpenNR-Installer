# OpenNR Installer

> **This project has ended.** The last version is 1.0.6, released in December 2026. It still works and can still be
> downloaded, but nobody maintains it: there will be no fixes and no support for new drivers or games, and issues and
> pull requests may get no answer.
>
> The code is free software under the MIT license. Forks are welcome: keep the license and the credits, and use a name of your
> own. Start with [BUILDING.md](BUILDING.md) and [RELEASING.md](RELEASING.md).
>
> The installer needs files from other servers. If one of them goes away, that part can no longer be installed; what is
> already installed in a game keeps working. Keep a copy of the files you use.

An app for Windows, with an experimental Linux version, that sets up OpenNR, NVIDIA's DLSS 5 neural rendering (NR) and DLSS Ray Reconstruction on AMD Radeon
cards, in your games. It finds your games, works out which renderer each one uses, downloads and checks every file,
installs it, and takes it all back out again.

Discord: <https://discord.gg/2Tvt9KNWTt>

Ko-fi: <https://ko-fi.com/T6T213OVFE>

## Download

Get `OpenNR-Installer.exe` from [Releases](https://github.com/zmodelerlover/OpenNR-Installer/releases). It's one file
and needs nothing else installed. Releases also carry the same exe as `AMD-NR-ReShade-Installer.exe`, the old name,
so older copies can still update themselves, and a `.zip` with the exe and its lists.

On Linux get `OpenNR-Installer-linux.tar.gz`: unpack it and run `./OpenNR-Installer`. The bare
`OpenNR-Installer-linux-x64` on the same page is what the app updates itself from.

## Linux (experimental)

Games run through Proton on Mesa's RADV driver. The app installs the OptiScaler route there, with OpenRR, OpenSR,
OpenFG and the mochizuki runtime; ReShade, danielblnc and lmxxf are Windows only.

- It finds the games of Steam (native, Flatpak and Snap, every library), Heroic (Epic, GOG, Amazon and your own), Lutris
  and Bottles, and takes any folder by hand.
- Nothing to paste in the launch options: an install sets the game's own Proton prefix, for its executable only, and an
  uninstall takes that back. Where it cannot, the game's page shows the line and where it goes.
- Use Proton Experimental or GE-Proton 11, and start the game once before installing. The check says when the game's Proton,
  Mesa or the Vulkan driver is not enough.
- It needs a desktop session (X11 or XWayland) with libX11, libICE, libSM and fontconfig, which a desktop distribution
  already has; started without them it says which one is missing. It runs without the system's ICU library too.
- `./OpenNR-Installer --self-test` tests installing on a game it makes itself in a temporary folder and writes a report.

Only the RX 9070 XT has been tested on Linux. RX 7000 and RX 6000 cards are offered the same modules as on Windows,
untested. Requirements, limits and logs:
[OpenNR on Linux](https://github.com/MatheusFerreiraS/OpenNR-OptiScaler/blob/dlss-neural-rendering/docs/LINUX.md).

## Supported GPUs

| | Radeon cards |
|---|---|
| danielblnc runtime | RX 6000, RX 7000, RX 9000 with HIP 7 (RX 6000 needs AMD's HIP SDK 7.2) |
| lmxxf runtime | RX 9070 and RX 9060 series |
| mochizuki runtime | RX 9000; RX 7000, RDNA3 APUs and RX 6000 on experimental networks |
| OpenRR (Ray Reconstruction) | RX 9000; RX 7000 and RDNA3 / RDNA 3.5 graphics experimental |
| OpenSR (Super Resolution) | RX 9000; RX 7000 and RDNA3 / RDNA 3.5 graphics experimental; RX 6000 experimental, preset K only |
| OpenFG (Frame Generation) | RX 9000; RX 7000 and RDNA3 / RDNA 3.5 graphics experimental |

The first-run wizard checks your card and driver, and the **This machine** page keeps showing them.

## How it works

1. **Scan** reads Steam, Epic, GOG, EA, Ubisoft, Battle.net and Xbox, or add a folder or an emulator by hand.
2. Open a game and pick a route:
   - **OptiScaler** (recommended): the [OpenNR OptiScaler fork](https://github.com/MatheusFerreiraS/OpenNR-OptiScaler)
     runs NR inside the game's DLSS, FSR or XeSS, with the game's own depth and motion vectors, or on the finished
     frame when there is no upscaler. D3D12, D3D11, D3D10, Vulkan, OpenGL and D3D9, 64-bit and 32-bit.
   - **ReShade + add-on**: the [OpenNR ReShade add-on](https://github.com/zmodelerlover/OpenNR-ReShade), for
     emulators, D3D8 and whatever the OptiScaler route doesn't take. The installer adds ReShade with full add-on
     support.
3. Pick which NR runtimes go in that game (danielblnc, lmxxf, mochizuki). Unticked ones are not downloaded.
4. Install. In game, press **Insert** for OptiScaler (Neural tab) or **Home** for ReShade (Add-ons tab).

## Features

- **Per-game runtime picker** and a version menu for the OptiScaler fork and the add-on, remembered per game.
- **OpenSR and OpenFG tiles** (OptiScaler route): our own DLSS Super Resolution and Frame Generation runtimes, built from
  the game's own DLSS files. OpenSR runs in D3D12 games only.
- **OpenRR card** (OptiScaler route, ticked by default on RX 9000): our own DLSS Ray Reconstruction runtime for D3D12 and Vulkan games. It
  needs `nvngx_dlssd.dll`; when the game has a version other than 310.9.1, the installer gets 310.9.1 from NVIDIA's own GitHub
  and keeps the game's file in the backup.
- **NRLive tab**: Caliel's [NRLive](https://github.com/Caliel666/NRLive) plays a game scaled in a window of its own,
  with FSR, frame generation and NR on top, without touching the game's files. Meant for games with anti-cheat.
- **REFramework** (praydog, MIT) for RE Engine games: an optional card per game, on where OptiScaler does not run without it (Resident Evil Requiem and three others) and off where online play makes injection risky.
- **Last session**: whether NR ran the last time you played, read from the logs, and what went wrong if not.
- **NR settings** export and import per game.
- **Show on Discord**: your Discord profile shows that you use the installer and which game's page you are on. It only talks
  to the Discord app on your PC. On by default, and Settings turns it off.
- **Report a problem**: packs the logs and the folder listing into one zip to share. Nothing is sent anywhere.
- Every file is pinned by SHA-256 and checked before it goes into a game folder. Everything replaced is backed up,
  and uninstall puts it back.
- 20 languages, plus Pirate English.

Files are downloaded from the [zmodelerlover/amd-nr](https://huggingface.co/datasets/zmodelerlover/amd-nr) dataset on
Hugging Face, plus GitHub releases. If Hugging Face does not answer, the list of files is read from
[OpenNR-Extras](https://github.com/zmodelerlover/OpenNR-Extras). **Import files...** takes files you downloaded yourself.

FiveM has its own route. It has its own anti-cheat, so check your server's rules first; you use it at your own risk.

## Building

```powershell
dotnet test
powershell -ExecutionPolicy Bypass -File tools\gate.ps1 -Ui
```

The .NET SDK 10.0.405 or a newer 10.0, on Windows. [BUILDING.md](BUILDING.md) has the details, [DEVELOPMENT.md](DEVELOPMENT.md) explains the
code, and [RELEASING.md](RELEASING.md) the steps of a release. The Linux version is built there too, by `tools\pack-linux.ps1` (PowerShell 7).
`tools\gate.ps1` runs the build, the tests and a line limit per file; `-Ui` also renders every
page headless against a throwaway `AMDNR_HOME`.

## Credits

- [DLSS-NR-on-AMD](https://github.com/danielblnc/DLSS-NR-on-AMD) by danielblnc: the closed-source runtime and its
  weights. Not reimplemented or kept in this repository.
- [lmxxf/dlss5-on-amd-9070xt-porting](https://github.com/lmxxf/dlss5-on-amd-9070xt-porting) (MIT) and
  [mochizuki0323/DLSSNR-AMD](https://gitlab.com/mochizuki0323/DLSSNR-AMD) (MIT): the open-source runtimes, as built
  by the OpenNR OptiScaler fork (GPL-3.0). Their licences go into the game folder with them.
- [NRLive](https://github.com/Caliel666/NRLive) by Caliel (GPL-3.0), downloaded on demand.
- Person protection: [ONNX Runtime](https://github.com/microsoft/onnxruntime) (MIT), YuNet (MIT) and PP-HumanSeg
  (Apache-2.0) from the [OpenCV Zoo](https://github.com/opencv/opencv_zoo), and
  [Ultralytics YOLO11n-seg](https://github.com/ultralytics/ultralytics) (AGPL-3.0). Licences in `person-model\`.
- The install engine is ported from the Rust installer in
  [dlss5-neural-amd](https://github.com/zmodelerlover/dlss5-neural-amd) (MIT).
- The app's shape follows [Optiscaler-Client](https://github.com/Optiscaler-Client/Optiscaler-Client) (GPL-3.0). None
  of its code is used here.

None of NVIDIA's model weights are in this repository. The NR weights come from NVIDIA's models and are downloaded or
made on your PC.

## License

MIT, see `LICENSE`.
