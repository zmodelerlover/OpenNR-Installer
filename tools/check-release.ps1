<#
    Run this before publishing, and after, against whatever is live.

    v0.3.0 went out with <Version>0.2.0</Version> still in the csproj. The auto updater compares
    the newest GitHub release tag against the running assembly's own version, so an exe that
    under-reports itself is offered the same update for ever: download, replace, restart, still
    older than the tag, offer again. Nobody sees a crash, the version in the corner just never
    changes, and every existing install re-downloads 49 MB on every launch.

    Three things have to agree and nothing in the build knew that:

      1. src/AmdNr.App/AmdNr.App.csproj   <Version>
      2. the published exe's own FileVersion
      3. the GitHub release tag it is attached to

    This checks all three, and checks the asset on the release is byte for byte the exe that was
    built rather than a stale upload left behind by a re-publish.

    .EXAMPLE
      ./tools/check-release.ps1
      ./tools/check-release.ps1 -Exe publish-v0.8.5/OpenNR-Installer.exe
#>
param(
    [string]$Exe = '',
    [string]$Repo = 'zmodelerlover/OpenNR-Installer'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$fail = $false
function Bad([string]$m) { Write-Host "  FAIL  $m" -ForegroundColor Red; $script:fail = $true }
function Ok([string]$m)  { Write-Host "  ok    $m" -ForegroundColor Green }

# 1. what the project says it is
$csproj = Join-Path $root 'src/AmdNr.App/AmdNr.App.csproj'
$declared = ([regex]'<Version>([^<]+)</Version>').Match((Get-Content $csproj -Raw)).Groups[1].Value
if (-not $declared) { Bad 'the csproj declares no <Version>; the exe would report 1.0.0'; exit 1 }
Write-Host "csproj <Version>: $declared"

# 2. what the built exe says it is
if (-not $Exe) { $Exe = Join-Path $root "publish-v$declared/OpenNR-Installer.exe" }
if (Test-Path $Exe) {
    # A hotfix carries a fourth number (0.7.5.1); a release shows three.
    $built = [version](Get-Item $Exe).VersionInfo.FileVersion
    $says = if ($built.Revision -gt 0) { $built.ToString(4) } else { $built.ToString(3) }
    if ($says -eq $declared) { Ok "the built exe reports $declared" }
    else { Bad "the built exe reports $says, the csproj says $declared" }
} else {
    Write-Host "  skip  no exe at $Exe; run dotnet publish first" -ForegroundColor Yellow
}

# 2b. the payload list built into the exe and shipped beside it: no pin still a placeholder (64 zeros).
#     That is a release being prepared; this build hides it, the installers already out there would not.
foreach ($list in @((Join-Path $root 'payload/payload.json'), (Join-Path (Split-Path $Exe -Parent) 'payload.json'))) {
    if (-not (Test-Path $list)) { continue }
    $zeros = [regex]::Matches((Get-Content $list -Raw), '"sha256":\s*"0{64}"').Count
    if ($zeros -gt 0) { Bad "$list still has $zeros placeholder pin(s); run tools/pin-optiscaler.ps1 and tools/pin-mochizuki.ps1" }
    else { Ok "$list has no placeholder pins" }
}

# 3. what the newest release is tagged, and what is actually attached to it
$latest = gh api "repos/$Repo/releases/latest" --jq '.tag_name' 2>$null
if (-not $latest) {
    Write-Host '  skip  could not reach GitHub' -ForegroundColor Yellow
} else {
    $tag = $latest.TrimStart('v')
    if ($tag -eq $declared) { Ok "the newest release is tagged v$tag, which matches" }
    else { Bad "the newest release is tagged v$tag but the csproj says $declared. The updater would offer that release for ever, because the exe it hands out still calls itself $declared." }

    if (Test-Path $Exe) {
        $want = (Get-FileHash $Exe -Algorithm SHA256).Hash.ToLower()
        # `gh release download`, not `gh api ... > file`: in Windows PowerShell the `>` operator
        # is a TEXT redirect, so it re-encodes the bytes on the way out and every binary compared
        # that way looks corrupted. This check reported a stale asset that was not stale.
        $dir = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        try {
            # The installers from before the rename update from AMD-NR-ReShade-Installer.exe, so the same exe
            # goes up under both names (and both lines in SHA256SUMS.txt).
            foreach ($name in 'OpenNR-Installer.exe', 'AMD-NR-ReShade-Installer.exe') {
                gh release download $latest --repo $Repo --pattern $name --dir $dir 2>$null
                $file = Join-Path $dir $name
                if (-not (Test-Path $file)) { Bad "the release has no $name"; continue }
                $got = (Get-FileHash $file -Algorithm SHA256).Hash.ToLower()
                if ($got -eq $want) { Ok "$name on the release is the exe that was built" }
                else { Bad "$name on the release is NOT the exe that was built; a stale upload is live" }
            }
            # From v1.0.3 the Linux files too (tools/pack-linux.ps1): the app there updates from the bare one, by its sum.
            if ([version]$declared -ge [version]'1.0.3') {
                gh release download $latest --repo $Repo --pattern 'SHA256SUMS.txt' --dir $dir --clobber 2>$null
                foreach ($name in 'OpenNR-Installer-linux-x64', 'OpenNR-Installer-linux.tar.gz') {
                    gh release download $latest --repo $Repo --pattern $name --dir $dir 2>$null
                    $file = Join-Path $dir $name
                    if (-not (Test-Path $file)) { Bad "the release has no $name"; continue }
                    $got = (Get-FileHash $file -Algorithm SHA256).Hash.ToLower()
                    if ((Get-Content (Join-Path $dir 'SHA256SUMS.txt') -Raw) -match "$got\s+\*?$([regex]::Escape($name))") { Ok "$name is in SHA256SUMS.txt" }
                    else { Bad "$name does not match SHA256SUMS.txt, so Linux could not update itself" }
                }
            }
            # From v1.0.2 the installer updates itself only from sums signed with the key in AppUpdater.SumsKey.
            gh release download $latest --repo $Repo --pattern 'SHA256SUMS.txt*' --dir $dir --clobber 2>$null
            $sums = Join-Path $dir 'SHA256SUMS.txt'
            if (-not (Test-Path "$sums.sig")) { Bad "the release has no SHA256SUMS.txt.sig (tools/sign-sums.ps1)" }
            elseif ($PSVersionTable.PSVersion.Major -lt 7) { Bad 'run this with pwsh 7 to check SHA256SUMS.txt.sig' }
            else {
                $src = Get-Content (Join-Path $root 'src/AmdNr.Core/Payload/AppUpdater.cs') -Raw
                $pub = [regex]::Match($src, 'SumsKey = "([^"]+)"').Groups[1].Value
                $ec = [System.Security.Cryptography.ECDsa]::Create()
                $ec.ImportSubjectPublicKeyInfo([Convert]::FromBase64String($pub), [ref]0)
                $sig = [Convert]::FromBase64String((Get-Content "$sums.sig" -Raw).Trim())
                if ($ec.VerifyData([IO.File]::ReadAllBytes($sums), $sig, [System.Security.Cryptography.HashAlgorithmName]::SHA256)) {
                    Ok 'SHA256SUMS.txt.sig verifies with AppUpdater.SumsKey'
                } else { Bad 'SHA256SUMS.txt.sig does not verify with AppUpdater.SumsKey' }
            }
        } finally { Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

if ($fail) { Write-Host "`nDo not publish." -ForegroundColor Red; exit 1 }
Write-Host "`nVersions agree." -ForegroundColor Green
