#Requires -Version 7
<#
.SYNOPSIS
  Pins OpenSR and OpenFG (this project's DLSS Super Resolution and Frame Generation runtimes) in one OptiScaler
  release of payload.json.

.DESCRIPTION
  -From is laid out the way a game folder receives them (the 0.7.0 test package):

      OpenSrRuntime.dll
      opensr\*.spv, opensr\aco\*             RX 9000 (and the RX 7000 probe)
      opensr\radv\*.spv                      RX 9000 on Linux (Mesa's RADV), when there
      opensr-gfx11\*                         RX 7000 kernels and rdna3.txt
      opensr-gfx103\*                        RX 6000 kernels (preset K only) and rdna2.txt, when there
      OpenSrRuntimeAco.dll
      opensr-aco\*.spv                       RX 9000 on Windows, when there, with
      opensr-aco\aco\gfx1200\*, gfx1201\*   their ACO records
      OpenFgRuntime.dll
      openfg\*.spv, openfg\net\*.spv         RX 9000
      openfg\net-gfx11\*.spv                 RX 7000 networks
      licenses\opensr\*, licenses\openfg\*   LICENSE, THIRD_PARTY.md and the permissions: into each archive, not installed

  Anything else there (dxgi.dll, the mochizuki files, notes, opensr\lang\ of the ASI plugin) is ignored. A payload path
  is two levels deep at most, so a folder below opensr\, opensr-aco\ or openfg\ is spelled with a dot (opensr.aco/x for
  opensr\aco\x, Work.OpenSrFgDestination). What this does:

    1. writes <Out>\opensr-<version>.zip, opensr-gfx11-<version>.zip (opensr-gfx103-<version>.zip, opensr-radv-<version>.zip, opensr-aco-<version>.zip), openfg-<version>.zip and openfg-gfx11-<version>.zip,
       in ordinal order and with a fixed timestamp, so the same files always make the same archives;
    2. writes releases.optiscaler[<release>].components.opensr, opensr-gfx11, opensr-gfx103, opensr-radv (Linux alone), opensr-aco (Windows alone), openfg and openfg-gfx11 (each archive and
       every file in it), which the installers already out there never ask for;
    3. refuses an NVIDIA file anywhere in -From's runtime folders (nvngx_*.dll): none is ever published;
    4. prints the upload commands. Nothing is uploaded here.

  -Url replaces the dataset base, for a test payload whose files sit beside the app.

.EXAMPLE
  .\tools\pin-opensr-openfg.ps1 -From ..\send\rc-0.7.0\cyberpunk -SrVersion 0.1.0 -FgVersion 0.1.0 -Release 0.7.0-opennr
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $From,
    [Parameter(Mandatory)] [string] $SrVersion,
    [Parameter(Mandatory)] [string] $FgVersion,
    [Parameter(Mandatory)] [string] $Release,
    [string] $Out = '',
    [string] $Manifest = '',
    [string] $Url = '',
    [string] $Repo = 'zmodelerlover/amd-nr'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Manifest) { $Manifest = Join-Path $root 'payload\payload.json' }
if (-not $Out) { $Out = Join-Path $root "publish-opensr-openfg-$Release" }   # publish-*/ is ignored by git
$base = if ($Url) { $Url.TrimEnd('/') } else { "https://huggingface.co/datasets/$Repo/resolve/main" }
function Fail($m) { Write-Host "FAIL  $m" -ForegroundColor Red; exit 1 }
function Good($m) { Write-Host "OK    $m" -ForegroundColor Green }
function Sha256File($path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $s = [IO.File]::OpenRead($path)
    try { return [Convert]::ToHexString($sha.ComputeHash($s)).ToLowerInvariant() } finally { $s.Dispose(); $sha.Dispose() }
}

# The files of one folder of -From under their payload folder; none, deeper or a name the app cannot install is refused.
function Folder($dir, $payload) {
    $full = Join-Path $From $dir
    if (-not (Test-Path -LiteralPath $full -PathType Container)) { Fail "$full is missing" }
    $k = @(Get-ChildItem -LiteralPath $full -File)
    if ($k.Count -eq 0) { Fail "$full is empty" }
    $odd = $k | Where-Object { $_.Name.Length -gt 96 -or $_.Name -like 'nvngx*' -or ($_.Extension -notin '.spv', '.txt', '.osra' -and $_.Name -notin 'manifest.json', 'manifest.msgpack') }
    if ($odd) { Fail "not a file the app installs from ${dir}: $($odd.Name -join ', ')" }
    $k | ForEach-Object { [pscustomobject]@{ Path = "$payload/$($_.Name)"; File = $_.FullName } }
}
function Runtime($name) {
    $p = Join-Path $From $name
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { Fail "$p is missing" }
    [pscustomobject]@{ Path = $name; File = $p }
}

New-Item -ItemType Directory -Force -Path $Out | Out-Null
$stamp = [DateTimeOffset]::new(2026, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
# The licence of the code in an archive and the permissions beside it, at the archive's root and not in extract: the app
# (every version) takes out of an archive only what extract lists.
function Notices($dir) {
    if (-not (Test-Path -LiteralPath (Join-Path $dir 'LICENSE') -PathType Leaf) -or -not (Test-Path -LiteralPath (Join-Path $dir 'THIRD_PARTY.md') -PathType Leaf)) { Fail "$dir needs LICENSE and THIRD_PARTY.md" }
    Get-ChildItem -LiteralPath $dir -File | ForEach-Object { [pscustomobject]@{ Path = $_.Name; File = $_.FullName; Notice = $true } }
}
$legal = @{ opensr = @(Notices (Join-Path $From 'licenses\opensr')); openfg = @(Notices (Join-Path $From 'licenses\openfg')) }
$uploads = @()
function Pack($component, $version, $files) {
    $files = @(@($files) + $legal[($component -split '-')[0]] | Sort-Object Path -Culture ([cultureinfo]::InvariantCulture))
    $zipName = "$component-$version.zip"
    $zipPath = Join-Path $Out $zipName
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    $extract = [System.Collections.Generic.List[object]]::new()
    $stream = [IO.File]::Open($zipPath, [IO.FileMode]::CreateNew)
    $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($f in $files) {
            $entry = $zip.CreateEntry($f.Path, [IO.Compression.CompressionLevel]::Optimal)
            $entry.LastWriteTime = $stamp
            $sink = $entry.Open()
            $source = [IO.File]::OpenRead($f.File)
            try { $source.CopyTo($sink) } finally { $source.Dispose(); $sink.Dispose() }
            if (-not $f.PSObject.Properties['Notice']) { $extract.Add([ordered]@{ name = [IO.Path]::GetFileName($f.Path); path = $f.Path; size = (Get-Item -LiteralPath $f.File).Length; sha256 = Sha256File $f.File }) }
        }
    } finally { $zip.Dispose(); $stream.Dispose() }
    Good "$zipPath  ($($files.Count) files)"
    $script:uploads += [pscustomobject]@{ Zip = $zipPath; At = "$component/$version/$zipName" }
    [ordered]@{
        version = $version
        files   = @([ordered]@{ name = $zipName; size = (Get-Item -LiteralPath $zipPath).Length; sha256 = (Sha256File $zipPath); url = "$base/$component/$version/$zipName" })
        extract = $extract.ToArray()
    }
}

$m = [IO.File]::ReadAllText($Manifest) | ConvertFrom-Json
$target = @($m.releases.optiscaler) | Where-Object { $_.version -eq $Release } | Select-Object -First 1
if (-not $target) { Fail "releases.optiscaler has no $Release. Run tools/pin-optiscaler.ps1 with its archive first" }
$c = $target.components
$c | Add-Member -NotePropertyName opensr -NotePropertyValue (Pack 'opensr' $SrVersion (
    @(Runtime 'OpenSrRuntime.dll') + @(Folder 'opensr' 'opensr') + @(Folder 'opensr\aco' 'opensr.aco'))) -Force
$c | Add-Member -NotePropertyName 'opensr-gfx11' -NotePropertyValue (Pack 'opensr-gfx11' $SrVersion (Folder 'opensr-gfx11' 'opensr-gfx11')) -Force
if (Test-Path -LiteralPath (Join-Path $From 'opensr-gfx103') -PathType Container) {
    $c | Add-Member -NotePropertyName 'opensr-gfx103' -NotePropertyValue (Pack 'opensr-gfx103' $SrVersion (Folder 'opensr-gfx103' 'opensr-gfx103')) -Force
}
if (Test-Path -LiteralPath (Join-Path $From 'opensr\radv') -PathType Container) {
    $c | Add-Member -NotePropertyName 'opensr-radv' -NotePropertyValue (Pack 'opensr-radv' $SrVersion (Folder 'opensr\radv' 'opensr.radv')) -Force
}
if (Test-Path -LiteralPath (Join-Path $From 'opensr-aco') -PathType Container) {
    $c | Add-Member -NotePropertyName 'opensr-aco' -NotePropertyValue (Pack 'opensr-aco' $SrVersion (
        @(Runtime 'OpenSrRuntimeAco.dll') + @(Folder 'opensr-aco' 'opensr-aco') + @(Folder 'opensr-aco\aco\gfx1200' 'opensr-aco.aco.gfx1200') +
        @(Folder 'opensr-aco\aco\gfx1201' 'opensr-aco.aco.gfx1201'))) -Force
}
$c | Add-Member -NotePropertyName openfg -NotePropertyValue (Pack 'openfg' $FgVersion (
    @(Runtime 'OpenFgRuntime.dll') + @(Folder 'openfg' 'openfg') + @(Folder 'openfg\net' 'openfg.net'))) -Force
$c | Add-Member -NotePropertyName 'openfg-gfx11' -NotePropertyValue (Pack 'openfg-gfx11' $FgVersion (Folder 'openfg\net-gfx11' 'openfg.net-gfx11')) -Force
[IO.File]::WriteAllText($Manifest, ($m | ConvertTo-Json -Depth 20), [Text.UTF8Encoding]::new($false))
Good "$Manifest  (opensr $SrVersion, openfg $FgVersion and their gfx11 kernels in $Release)"

Write-Host "`nUpload, before payload.json (each needs the owner's go-ahead):" -ForegroundColor Cyan
foreach ($u in $uploads) {
    Write-Host "  hf upload $Repo `"$($u.Zip)`" $($u.At) --repo-type dataset --commit-message `"$([IO.Path]::GetFileNameWithoutExtension($u.Zip))`""
}
