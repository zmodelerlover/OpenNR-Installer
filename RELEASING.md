# Releasing

How a release of OpenNR is made, and how a fork publishes its own. Replace every `<...>` with your own names.

## The pieces

| Piece | Where it is published | Who reads it |
|---|---|---|
| OptiScaler fork, OpenRR, OpenSR, OpenFG | releases on GitHub | people |
| The same parts as smaller zips, and the models | a public dataset on Hugging Face | the installer |
| `payload.json` (list of files) and `api-db.json` (list of games) | the same dataset, and a second copy on GitHub | the installer |
| The installer | releases on GitHub | people, and the installer when it updates itself |

## payload.json

`payload.json` says which files exist, where they are, and what they must be. `payload/README.md` in the installer repository
explains every field. For each file:

- `url`: where it is
- `mirrors`: more addresses for the same file, used if the first one fails
- `size`: the size in bytes
- `sha256`: the hash

The installer refuses a file with another size or hash. To get both numbers in PowerShell:

```powershell
(Get-Item file.zip).Length
(Get-FileHash file.zip -Algorithm SHA256).Hash.ToLower()
```

Rules:

- **Never change the bytes of a file under an old version number.** Installers keep downloaded files by version, so a changed
  file looks broken to everyone who has the old one. New bytes need a new version and a new address.
- Keep the old versions under `releases`, so players can go back.
- The scripts `tools\pin-*.ps1` write the entries. `payload.json` must end up the same in all places: inside the installer
  program, on Hugging Face and in the GitHub copy.

## Order

Files go out first and the list last. This way the list never names a file that does not exist yet.

1. **Prepare, nothing public.** Commit the versions. Build everything. Make the zips and a `SHA256SUMS.txt` for each release. Look
   inside every zip: no NVIDIA files, no logs, no PDB files, no paths of your PC. Write the final `payload.json`. Run the tests.
2. **OptiScaler, OpenRR, OpenSR and OpenFG on GitHub.** Push, tag, release. Download each file again and compare the hash.
3. **The installer on GitHub.** Build it with the final `payload.json` and `api-db.json` inside. Put these seven files in one
   draft release:
   - `OpenNR-Installer.exe`
   - `AMD-NR-ReShade-Installer.exe`: the same program under its old name, so that very old copies can update
   - `OpenNR-Installer-linux-x64`
   - `OpenNR-Installer-linux.tar.gz`
   - `OpenNR-Installer-v<version>.zip`: the exe with `payload.json`, `api-db.json` and `config.json`
   - `SHA256SUMS.txt`: the hashes of the five files above
   - `SHA256SUMS.txt.sig`: the signature (next section). Sign last, when the other files will not change any more

   Publish the draft, then run `tools\check-release.ps1 -Exe <exe> -Repo <owner>/<repo>`. It must end with "Versions agree".
   The release tag must be the version inside the program. If the program says an older number, it offers the same update forever.
4. **Hugging Face.** Log in with `hf auth login`, then:

   ```powershell
   .\tools\publish-payload.ps1 -Repo <user>/<dataset> -From <folder with the new zips>
   .\tools\publish-payload.ps1 -Repo <user>/<dataset> -Verify
   ```

   The first command sends the zips, then the list, and points `src\AmdNr.App\config.json` at your dataset. The second downloads
   everything again and checks it. After this step players get the new version.
5. **The second copy.** Put the same `payload.json` **and** the same `api-db.json` in the GitHub repository used as the second copy.
6. **Announce it.** Ask people to update the installer first.

To undo a release, publish a higher version. Putting the old list back only stops new installs.

## The signature

The installer updates itself only from a release whose `SHA256SUMS.txt` is signed. The signature is ECDSA P-256 over the
bytes of the file, written as base64 in `SHA256SUMS.txt.sig`. The public key is inside the program (`SumsKey` in
`src\AmdNr.Core\Payload\AppUpdater.cs`). The private key is never in a repository.

```powershell
pwsh tools\sign-sums.ps1 <path>\SHA256SUMS.txt -Key <your private key>.pem
```

Always pass `-Key`. The default is a path on the original maintainer's PC.

## What happens when something disappears

| What is gone or wrong | What the player sees |
|---|---|
| `SHA256SUMS.txt.sig` or `SHA256SUMS.txt` is not in the release | The installer still says there is a new version, but the button opens the GitHub page instead of updating. The player can download by hand |
| The signature does not match the key in the program | "The update's SHA256SUMS.txt is not signed by the key this app trusts. Nothing was downloaded." The old version keeps working |
| The program does not match its hash | The update stops. Nothing is replaced |
| The installer's GitHub repository is gone, or there is no internet | No update is found. The program keeps working |
| `payload.json` can't be read from the internet | The installer uses the last copy it has: in its data folder, beside the program, or inside the program |
| One payload file is gone | "Could not download <file>". That part can't be installed on a new PC. A copy already downloaded still installs, and games already set up keep working |
| A payload file was changed | The hash does not match and the file is refused |
| The private key is lost | Nobody can publish an update that existing installers accept by themselves. Players must download the new one by hand |

Installing and removing games does not use the signature.

## Making a fork publish its own files

### 1. Your own list of files

`config.json` beside the program sets the addresses, with no new build. A `config.json` in the program's data folder
(`%AppData%\AmdNrInstaller` on Windows, `~/.local/share/AmdNrInstaller` on Linux) wins over it.

```json
{
  "App":   { "Owner": "<your GitHub name>", "Repo": "<your installer repository>" },
  "Addon": { "Owner": "<owner>", "Repo": "<ReShade add-on repository>" },
  "Payload": {
    "ManifestUrl": "https://huggingface.co/datasets/<user>/<dataset>/resolve/main/payload.json",
    "ApiDbUrl":    "https://huggingface.co/datasets/<user>/<dataset>/resolve/main/api-db.json",
    "Owner": "<your GitHub name>",
    "Repo": "<repository with the second copy>",
    "Branch": "main",
    "File": "payload.json"
  }
}
```

- `App`: where the installer looks for its own updates.
- `ManifestUrl` and `ApiDbUrl`: any web address that gives the file. It does not have to be Hugging Face.
- `Owner`, `Repo`, `Branch`, `File`: the second address for `payload.json`, on GitHub. **Write them.** Without `Owner` and `Repo`
  there is no second address.

The exe alone, without a `config.json`, uses the addresses compiled in. For a fork change those too, in
`src\AmdNr.App\Services\AppConfig.cs`, and the links to the project in the same file.

The list still names files on the original servers. They work while those servers exist. **Copy them to your own place early**:
download each file with the hash it has in the list, upload it, and change `url`. The hash stays the same.

### 2. Your own key

Make a pair of keys with OpenSSL:

```
openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out private.pem
openssl pkey -in private.pem -pubout -outform DER | openssl base64 -A
```

The second command prints one line of text. Put it in `SumsKey` in `src\AmdNr.Core\Payload\AppUpdater.cs`, build again, and sign
your releases with `private.pem`. Keep that file out of the repository, with a copy in a safe place.

Installers that people already have look for updates in the original repository and trust only the original key. They will not
move to a fork by themselves: people must download your installer once.

### 3. Your own name

Change the program's name and icon, so nobody thinks your version comes from the original project. Keep the MIT license
text and the credits.
