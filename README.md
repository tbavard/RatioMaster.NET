RatioMaster.NET
===============

RatioMaster.NET is a small standalone application which fakes upload and download stats of a torrent to almost all bittorrent trackers.

This means that it does NOT rely on your bittorrent client (uTorrent, qBittorrent, Transmission and etc.) and it will NOT download/upload the files on a torrent - it only can fake download/upload.

RatioMaster.NET has built-in emulations for the most commonly used BitTorrent clients: uTorrent, BitTorrent, qBittorrent, Transmission, Deluge, rTorrent, BitComet and Vuze (see `src/RatioMaster.Core/Clients/clients.json`).

![The torrent list with the details of the selected torrent](docs/screenshots/torrents.png)

| Log | Settings |
|---|---|
| ![The log, with one color per torrent](docs/screenshots/log.png) | ![The settings](docs/screenshots/settings.png) |

## Features

- Emulation of 21 client versions (peer id, key, headers and query format)
- Several torrents at once, with live upload/download counters, ratio and swarm size
- A status dot for each torrent, filters by status (active, errors, stopped) with their counts, a search box and the total speeds
- HTTP, HTTPS and UDP trackers
- Random speed variation every second and/or at every announce
- Automatic stop conditions (time, uploaded, downloaded, seeders, leechers, ratio over all runs)
- Totals and ratio kept across runs, torrents resumed at launch, optional start with Windows and notifications
- HTTP, SOCKS4, SOCKS4a and SOCKS5 proxies
- Reading the peer id and key of a running client from its memory ("Read from running client")
- Optional listener answering BitTorrent handshakes on the announced port
- Minimize or close to the notification area

## Repository layout

| Folder | Content |
|---|---|
| `src/RatioMaster.Core` | UI-free library: bencode, torrent files, client emulation, tracker transport, announce engine |
| `src/RatioMaster.Core.Tests` | xUnit tests for the core |
| `src/RatioMaster.App` | WinUI 3 application (unpackaged, self-contained when published) |
| `src/RatioMaster.App.Tests` | xUnit tests for the parts of the application that do not need WinUI (settings, torrent list, updater) |
| `src/RatioMaster.Launcher` | Small native executable placed at the root of the published folder; it starts `app\RatioMaster.exe` |
| `docs/screenshots` | Pictures used in this README, taken with fake torrents and a local fake tracker |

## Building

Requirements: Windows 10 1809 or later and the .NET 10 SDK (`global.json` picks the 10.0.4xx band). Package versions are fixed by the
`packages.lock.json` files; after changing a package, run `dotnet restore src/RatioMaster.slnx` and commit the updated lock files.

```
dotnet build src/RatioMaster.slnx
dotnet test src/RatioMaster.slnx
dotnet run --project src/RatioMaster.App -p:Platform=x64
```

To produce a self-contained build that needs no runtime installed (about 235 MB, 93 MB zipped):

```
dotnet publish src/RatioMaster.App/RatioMaster.App.csproj -c Release -p:Platform=x64 -r win-x64 --self-contained true -p:WindowsAppSDKSelfContained=true -o artifacts/RatioMaster-win-x64/app
dotnet publish src/RatioMaster.Launcher/RatioMaster.Launcher.csproj -c Release -r win-x64 -o artifacts/RatioMaster-win-x64
```

The published folder holds only `RatioMaster.exe` (the launcher) and the `app` folder with the binaries.
The launcher is compiled with native AOT, which needs the Visual Studio C++ build tools.

The GitHub Actions workflow builds, tests and publishes this artifact on every push and pull request.

## Releases

Binaries are published on the GitHub Releases page as `RatioMaster-<version>-win-x64.zip` (self-contained, nothing to install).
To publish a version:

1. Set `<Version>` in `src/Directory.Build.props` and describe the changes under a `## <version>` heading in `CHANGELOG.md`.
2. Commit, then create and push a tag named `v<version>`:

   ```
   git tag -a v2.2.0 -m "RatioMaster 2.2.0"
   git push origin v2.2.0
   ```

The `Release` workflow checks that the tag matches the project version, builds, runs the tests, zips the application and
creates the release with the notes from `CHANGELOG.md` (it fails when that section is missing) and a `SHA256SUMS.txt` file. The build
runs with read-only rights; only the last step, which runs no build code, may create the release. A tag with a suffix (for example `v2.1.0-beta.1`) is published as a pre-release.
The executable is not code-signed, so Windows SmartScreen may warn on the first launch.

## Updates

RatioMaster looks for a newer version on the GitHub Releases page a few seconds after it starts (this can be turned off in the
settings; pre-releases are only offered on request or when you already run one). When a version is available, a bar offers to:

- **Install and restart**: the archive is downloaded (it can be cancelled, and fails if nothing arrives for 30 seconds), checked
  (size and the SHA-256 published by GitHub) and unpacked in `%LocalAppData%\RatioMaster\update`. RatioMaster stops its torrents
  properly and closes, and the new version replaces the application files and starts. Other files kept in the folder (your own
  `.torrent` files, for example) stay where they are.
  The previous version is kept in a `<folder>.update-backup` folder next to the installed one until the new version has shown its
  window. It is put back if the copy fails, if a file is missing after the copy (an antivirus may remove one), or if the new version
  does not start.
- **Release notes**: opens the release page.
- **Skip this version**: stops offering this version. A newer version is still offered, and *About > Check for updates* always reports it.

A copy that runs from a build folder, or that is installed in a folder that needs administrator rights, only gets the link to the release page.
Only HTTPS addresses served by GitHub are accepted for the download. The log of an installation is written to
`%LocalAppData%\RatioMaster\update.log`.

For this to work, a release must contain an archive named `RatioMaster-<version>-win-x64.zip` that holds the application folder,
which is what the `Release` workflow produces.

## Settings

User settings are stored in `%AppData%\RatioMaster\settings.json`. The proxy password is encrypted with
Windows DPAPI for the current user. On first start, the settings of the previous (Windows Forms) version are imported
from `%AppData%\RatioMaster.NET\settings.json`.

Added torrents are kept in `%AppData%\RatioMaster\torrents` together with their per-torrent options.

## Credits

RatioMaster.NET was created by [Nikolay Kostov](https://github.com/NikolayIT/RatioMaster.NET). This version is a complete rewrite on .NET 10 and WinUI 3 that keeps the original idea and its list of emulated clients. It is released under the same MIT license, which keeps the original copyright notice. Most client profiles (peer id, key, headers and query formats) and the escaping rules come from the author's own 2026 rewrite of the original project.
