#Requires -Version 7
<#
.SYNOPSIS
  Builds the Linux installer and the two files a release carries for it.

.DESCRIPTION
    OpenNR-Installer-linux-x64       the executable alone: what the app updates itself from (AppUpdate.ExeAsset)
    OpenNR-Installer-linux.tar.gz    what people download: the executable (0755) with payload.json, api-db.json,
                                     config.json and a README.txt, in a folder of its own

  Both go in SHA256SUMS.txt BEFORE tools/sign-sums.ps1 signs it; the lines are printed at the end. No AppImage: the
  file is already self-contained, adds itself to the applications menu and replaces itself in place, and an AppImage
  would be a read-only image the update could not write to. Nothing is uploaded here.

.EXAMPLE
  ./tools/pack-linux.ps1 -Out publish-v1.0.3-linux
#>
param([string]$Out = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$version = ([regex]'<Version>([^<]+)</Version>').Match((Get-Content (Join-Path $root 'src/AmdNr.App/AmdNr.App.csproj') -Raw)).Groups[1].Value
if (-not $Out) { $Out = Join-Path $root "publish-v$version-linux" }   # publish-*/ is ignored by git
$bin = Join-Path $Out 'bin'
dotnet publish (Join-Path $root 'src/AmdNr.App/AmdNr.App.csproj') -c Release -p:OpenNrLinux=true -o $bin -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'publish failed' }
$exe = Join-Path $bin 'OpenNR-Installer'
$head = [IO.File]::ReadAllBytes($exe)[0..19]
if ([Text.Encoding]::ASCII.GetString($head, 1, 3) -ne 'ELF' -or $head[18] -ne 0x3e) { throw "$exe is not an x86-64 ELF" }

$readme = @"
OpenNR Installer $version for Linux (x86-64)

  tar -xzf OpenNR-Installer-linux.tar.gz
  cd OpenNR-Installer-linux
  ./OpenNR-Installer

Needs X11 or XWayland, Mesa's RADV driver and, for the games, Proton Experimental or GE-Proton 11.
It finds the games of Steam (native, Flatpak, Snap), Heroic, Lutris and Bottles; any other folder can be added by hand.
Settings has a button that adds it to the applications menu. Its data is in ~/.local/share/AmdNrInstaller.

Something wrong? This tests installing on a game it makes itself in a temporary folder, and writes a report:
  ./OpenNR-Installer --self-test
"@ -replace "`r", ''

$tar = Join-Path $Out 'OpenNR-Installer-linux.tar.gz'
$stream = [IO.File]::Create($tar)
$gzip = [IO.Compression.GZipStream]::new($stream, [IO.Compression.CompressionLevel]::SmallestSize)
$writer = [System.Formats.Tar.TarWriter]::new($gzip, [System.Formats.Tar.TarEntryFormat]::Pax)
function Add($name, [byte[]]$bytes, $mode) {
    $e = [System.Formats.Tar.PaxTarEntry]::new([System.Formats.Tar.TarEntryType]::RegularFile, "OpenNR-Installer-linux/$name")
    $e.Mode = [IO.UnixFileMode]$mode
    $e.DataStream = [IO.MemoryStream]::new($bytes)
    $writer.WriteEntry($e)
}
try {
    Add 'OpenNR-Installer' ([IO.File]::ReadAllBytes($exe)) 0x1ED   # 0755
    foreach ($f in 'payload.json', 'api-db.json', 'config.json') { Add $f ([IO.File]::ReadAllBytes((Join-Path $bin $f))) 0x1A4 }   # 0644
    Add 'README.txt' ([Text.Encoding]::UTF8.GetBytes($readme)) 0x1A4
} finally { $writer.Dispose(); $gzip.Dispose(); $stream.Dispose() }
$alone = Join-Path $Out 'OpenNR-Installer-linux-x64'
Copy-Item -LiteralPath $exe -Destination $alone -Force

Write-Host "`nFor SHA256SUMS.txt, before signing it:"
foreach ($f in $alone, $tar) { '{0}  {1}' -f (Get-FileHash $f -Algorithm SHA256).Hash.ToLower(), (Split-Path -Leaf $f) }
