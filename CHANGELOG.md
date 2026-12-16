# Changelog

The history of the versions up to 0.43 (Windows Forms) is kept in `HISTORY.TXT`.

## Unreleased

- RatioMaster checks GitHub for a newer version at startup and, with your agreement, downloads, verifies and installs it
- *Check for updates* in the About page, *Skip this version*, and the update options in the settings (check at startup, include pre-releases)

## 2.0.0

Complete rewrite on .NET 10.

- New WinUI 3 interface (Mica, light and dark themes, notification area icon)
- New `RatioMaster.Core` library, covered by automated tests
- Several torrents can run at the same time, each with its own client, speeds and stop condition
- Live counters: uploaded, downloaded, ratio, seeders, leechers, next announce
- The proxy password is encrypted with Windows DPAPI
- Settings of the previous version are imported on first start
- The identity (peer id, key, port) of a running client can be read from its memory
- `clients.json` can be customized from the settings (`%AppData%\RatioMaster\clients.json`)
- Only one instance runs at a time; starting it again shows the running one
- Failed announces are retried after one minute
- Self-contained build, no runtime to install
