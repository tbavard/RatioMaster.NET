RatioMaster.NET
===============

RatioMaster.NET is a small standalone application which fakes upload and download stats of a torrent to almost all bittorrent trackers.

This means that it does NOT rely on your bittorrent client (uTorrent, Azureus, BitComet, ABC and etc.) and it will NOT download/upload the files on a torrent - it only can fake download/upload.

RatioMaster.NET has built-in emulations for the most commonly used BitTorrent clients: uTorrent, BitComet, Azureus, ABC, BitLord, BTuga, BitTornado, Burst, BitTyrant, BitSpirit, Deluge, Transmission, qBittorrent and more (see `src/RatioMaster.Core/Clients/clients.json`).

## Build status

[![Build status](https://ci.appveyor.com/api/projects/status/16e65svfw87xdolo?svg=true)](https://ci.appveyor.com/project/NikolayIT/ratiomaster-net)

## Repository layout

The project is being rewritten on top of modern .NET. Both generations currently live side by side:

| Folder | Content |
|---|---|
| `src/` | New solution (`RatioMaster.slnx`), .NET 10 |
| `src/RatioMaster.Core` | UI-free library: bencode, torrent files, client emulation, tracker transport, announce engine |
| `src/RatioMaster.Core.Tests` | xUnit tests for the core |
| `src/RatioMaster.App` | WinUI 3 application (unpackaged) |
| `Source/` | Legacy Windows Forms application, kept until the new app reaches feature parity |

## Building

Requirements: Windows 10 1809 or later and the .NET 10 SDK.

```
dotnet build src/RatioMaster.slnx
dotnet test src/RatioMaster.slnx
dotnet run --project src/RatioMaster.App -p:Platform=x64
```

## Settings

User settings are stored in `%AppData%\RatioMaster\settings.json`.
