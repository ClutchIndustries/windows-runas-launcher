# Clutch RunAs Launcher

Launch Windows applications from a grid or a desktop shortcut. Each app can have its own arguments, account and administrator approval setting. The x64 MSI installs the launcher for everyone on the computer. Each Windows user has a separate library.

## Set up an app

1. Choose **Accounts** to save an account. Use `DOMAIN\user`, `SERVER\user` or a user principal name. A plain user name refers to this PC.
2. Choose **Add app**, browse for a trusted executable and name the tile. Enter any arguments exactly as the program expects them, including quotes around paths with spaces. Command-line arguments are visible to other software, so keep passwords out of them.
3. Choose a sign-in mode and save the app. Select the tile to launch it, or choose **Desktop shortcut** to open it directly from the desktop.

| Sign-in mode | Local access | Network access |
| --- | --- | --- |
| My current Windows account | Your Windows session | Your usual account |
| Run as another Windows user | The saved user's Windows profile | The saved user |
| Network only | The launching Windows session | The saved user for connections using Windows authentication |

For a program that needs both administrator rights and a different network account, choose **Network only** and enable **Ask for administrator approval before starting**. Approve the Windows prompt. The elevated launcher starts the program with [LOGON_NETCREDENTIALS_ONLY](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-createprocesswithlogonw). Windows checks the password when the program connects to a network resource. An application that starts another elevated process may lose that network identity.

Administrator approval also works with your current account. Running as another Windows user requires local sign-in rights and does not grant administrator approval. Use trusted executables in locations protected from unauthorized changes, especially for administrator launches.

## Saved data

The library and passwords use [Windows Data Protection](https://learn.microsoft.com/dotnet/api/system.security.cryptography.dataprotectionscope) for the current user. Keep the Windows profile secure. Other software running as that user can access the same protection. When approval is needed for a network-only launch, the original launcher passes the selected sign-in to the approved process through a temporary local pipe.

A shortcut refers to the app by ID and uses the latest settings. Removing an app leaves any shortcuts unusable. Unrecognized or invalid entries are skipped and omitted on the next save.

Run the MSI again to repair or uninstall. Uninstall leaves desktop shortcuts and the per-user library in place. To erase the library, close the launcher and delete `%APPDATA%\ClutchFrontier\WindowsRunasLauncher\config.dat` in that Windows profile.

## Build and release

Use the .NET 10 SDK and `wixl` with its UI extension on Linux. Run `bash build.sh v0.1.0` from the repository root for an unsigned local build of the Windows x64 executable and MSI in `publish/`.

Push a tag such as `v1.2.3` for a signed [release](.github/workflows/release.yml) or `v1.2.3-rc.1` for an unsigned prerelease. The [build script](build.sh) validates tag and Windows Installer version limits. Verify a manual download with `sha256sum -c <installer>.msi.sha256` from the directory containing both files.

**About → Update** verifies the MSI before starting Windows Installer. Stable builds offer stable updates only. Prerelease builds also offer newer prereleases. Use a new tag for each build because Windows Installer treats prereleases and their final release as the same numeric version.

Stable releases require [timestamped signatures](.github/workflows/sign.yml) on the launcher and MSI. Keep the [signing environment](https://github.com/ClutchIndustries/windows-runas-launcher/settings/environments) restricted to release tags. The shared Entra app needs a [federated credential](https://docs.github.com/en/actions/reference/security/oidc#immutable-subject-claims) for this repository and environment, with [signing permission](https://learn.microsoft.com/en-us/azure/artifact-signing/tutorial-assign-roles) scoped to the certificate profile.
