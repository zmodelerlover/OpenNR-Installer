#Requires -Version 7
<#
    Signs a release's SHA256SUMS.txt for the installer's self-update: writes SHA256SUMS.txt.sig beside it
    (base64 ECDSA P-256 over SHA-256 of the file's bytes). Upload the .sig with the sums; an installer from
    v1.0.2 on does not update itself from a release without it.

    The private key lives outside the repository, in %USERPROFILE%\.opennr-signing\installer-update.p8.pem.
    Its public half is AppUpdater.SumsKey. Lose the key and later releases cannot update in place;
    keep a copy offline.

    .EXAMPLE
      ./tools/sign-sums.ps1 D:\rel072\SHA256SUMS.txt
#>
param(
    [Parameter(Mandatory)][string]$Sums,
    [string]$Key = (Join-Path $env:USERPROFILE '.opennr-signing\installer-update.p8.pem')
)
$ErrorActionPreference = 'Stop'
$ec = [System.Security.Cryptography.ECDsa]::Create()
$ec.ImportFromPem([IO.File]::ReadAllText($Key))
$sig = $ec.SignData([IO.File]::ReadAllBytes($Sums), [System.Security.Cryptography.HashAlgorithmName]::SHA256)
$out = "$Sums.sig"
[IO.File]::WriteAllText($out, [Convert]::ToBase64String($sig))
Write-Host "wrote $out"
