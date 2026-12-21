# Changelog

The history of the versions up to 0.43 (Windows Forms) is kept in `HISTORY.TXT`.

## 2.3.4

- The context menu of the list can reorder the torrents by name (A-Z or Z-A) or by status; the order is kept
- Torrent names in the list take a single line
- New client profiles: qBittorrent 5.3.1 and 5.3.0, rTorrent 0.16.30 and 0.16.29
- The default client is now qBittorrent 5.3.1
- Fix: a click on an empty area of the torrent details no longer moves the focus to the Upload box

## 2.3.3

- The torrent under the pointer stands out clearly in the list, in dark mode especially
- The figures of the torrent details are centered under their labels
- Log messages are generated at build time and only formatted when their level is on

## 2.3.2

- Each torrent of the list and each section of its details is shown as a card
- Fix: a number field that is emptied (its clear button, or the text deleted) goes back to 0, or to its minimum, instead of showing NaN
- Fix: a click on an empty area takes the focus away from a text or number field, and so applies what was typed
- Number fields step by 10 with the arrows and by 50 with Page Up and Page Down (the announce interval keeps its step of 60)
- Every number field has the same compact spin buttons

## 2.3.1

- Fix: a "Ctrl+F" tooltip no longer shows up over the torrents page when the pointer rests on it
- The launcher is built with `Microsoft.DotNet.ILCompiler` 10.0.16, which fixes a known vulnerability of 10.0.8 (GHSA-p3jp-9v83-76w9)

## 2.3.0

- Fix: an update no longer deletes the files you keep in the RatioMaster folder (such as `.torrent` files); only the application files are replaced
- Fix: the previous version is put back when the new one does not start or when a file is missing after the copy
- Fix: a stalled update download fails after 30 seconds instead of waiting forever, and the download can be cancelled
- Fix: a pre-release build reports its full version (for example `2.3.0-beta.1`), so the final version is offered to it
- Fix: closing the window again while the torrents stop no longer skips the `stopped` announces and the save; a message shows that RatioMaster is stopping
- Fix: the progress of running torrents is saved every minute and when Windows ends the session, so a crash or a restart keeps it
- Fix: `stopped` is sent to every tracker that accepted the torrent, and no longer to a tracker that never did
- `left` counts only whole pieces, and `downloaded` and `uploaded` whole 16 KiB blocks, like a real client; a torrent started partly complete starts at the last whole piece
- Nothing is uploaded before the torrent has its first complete piece (a client with nothing cannot share); the log says so when a torrent starts with nothing done and nothing to download
- The `tracker id` a tracker gives is sent back to it with the next announces (BEP 3)
- After a failed or refused announce, each new failure in a row doubles the wait (1, 2, 4... up to 30 minutes) instead of retrying every minute forever; a refusal's `retry in` (BEP 31) or `interval` is followed, and `retry in: never` ends the torrent unless refusals are ignored
- The random upload variation can now reach its maximum
- The default upload speed for new installations is 200 KiB/s instead of 12000 KiB/s
- New stop condition *Ratio reached (all runs)*: the torrent stops once its ratio over all its runs reaches the value
- What each torrent sent and received is kept across runs and restarts; the details show these totals with the ratio over all runs, and the status bar the total sent of all time
- The torrents running when RatioMaster closes (or when Windows ends the session) start again at the next launch; this can be turned off in the settings
- New setting to start RatioMaster when you sign in to Windows, in the notification area when it is used, otherwise minimized
- Windows notifications when a torrent is refused or reaches its stop condition, and when an update is available, shown only when the window is not in front; a click opens RatioMaster (they can be turned off, and they keep the icon in the notification area)
- A running torrent refreshes only the figures that change every second instead of the whole row and details, and the buttons are refreshed only when a state changes
- Settings are written to disk after a short pause in the typing instead of at every key (the proxy password was encrypted at every key)
- A theme forced in the settings now also applies to dialogs and to the minimize, maximize and close buttons
- Status colors come from the Windows theme, so they stay readable in the light and high contrast themes; a torrent never started shows an empty circle
- Screen readers read the name and status of a torrent row
- The window opens where it was closed, with the same size, and maximized if it was
- Keyboard: Delete removes the selected torrent, F5 announces it, Ctrl+F goes to the search box
- The torrent menu can copy the name, the info hash or the tracker address
- The log can be saved to a text file; an empty log says "Nothing logged yet."
- Dropping a folder or another file says that only .torrent files are added; dropping a torrent already in the list selects it
- A custom peer ID that is not 20 bytes is pointed out under the box and refused at start, and a torrent that cannot start says why in its details
- Fix: two dialogs at once (for example several invalid files dropped) no longer crash RatioMaster
- Fix: a bencoded integer with a plus sign (`i+5e`), which bencode does not allow, is rejected
- Releases come with a `SHA256SUMS.txt` file next to the archive

## 2.2.0

- A lighter torrent list: two short lines per torrent (name and speeds, then size, tracker and emulated client), a colored dot for the status (green running, orange retrying, red refused, grey stopped) with the reason in a tooltip, a thin progress bar only while the torrent is incomplete, and the download speed only while it downloads
- The navigation pane lists All, Active, Errors and Stopped with their counts; a click filters the list
- A search box filters the list by name
- A status bar under the list shows the total upload and download speeds and what was sent during the session
- The toolbar buttons show only their icon, with a tooltip; the announce button shows the time left before it can be used
- The first torrent is selected automatically, and the details show size, number of files and tracker on one line (the full address and info-hash are in its tooltip)
- Sizes and speeds use KiB, MiB and GiB like the speed fields, with only the decimals that matter
- Log messages fit on one line; the whole text is in a tooltip and *Copy* still copies everything
- Every on/off option in Settings is a switch
- The details of a torrent read from top to bottom: name and status, three figures (uploaded, downloaded, ratio) with their speeds, the swarm and timing, then the speed fields that apply right away and the options that need the torrent stopped
- Smaller toolbar buttons and menus, a clearer selected row, and a slim status bar
- Fix: the peer listener could reset the connection right after answering, so a peer that sent more than its handshake could lose the answer; it now closes the connection cleanly. It also keeps its port to itself, so another program cannot take its connections
- The application folder holds only `RatioMaster.exe` and an `app` folder with the binaries and language files; the update moves an existing installation to this layout

## 2.1.1

- Fix: an update could not be installed when the RatioMaster folder was held open by another program (OneDrive, Explorer, an antivirus); the files are now moved one by one instead of renaming the folder

## 2.1.0

- The emulated client is picked in two lists, the client then its version; choosing a client selects its latest version
- The default client is now qBittorrent 5.2.4
- Tracker requests are written byte for byte like the emulated client: the escaping of the info-hash and of the tracker address is kept, header lines go out in the profile's order with nothing added (no more forced `Connection: close`), and the `Host` header follows the client (BitComet omits the port)
- Each client profile lists the characters it leaves unescaped in the info-hash and peer id
- HTTP, SOCKS4, SOCKS4a and SOCKS5 proxies are handled by RatioMaster itself; SOCKS4a and SOCKS5 let the proxy resolve the tracker name
- Raw `deflate` answers are decoded too
- Client profiles taken from the 2026 rewrite of the original project: uTorrent 3.6.0, BitTorrent 7.11.0, qBittorrent 5.2.4, 5.2.3, 5.1.4 and 4.6.7, Transmission 3.00 and 2.94, Deluge 2.2.0 and 2.1.1, rTorrent 0.16.25 and 0.9.6, BitComet 2.22, 1.20 and 1.03, Vuze 5.7.6.0 and 5.7.5.0
- Peer ids follow each client: Transmission's check character, uTorrent's SHA-1 check bytes and build number, libtorrent's unescaped characters; Transmission's key is a variable-length hex number; random bytes are never zero
- Vuze asks for fewer peers while seeding, BitComet 2.x keeps its numwant on stop, and older BitComet leaves its local address out of the started announce
- Removed: uTorrent 3.5.5, Transmission 4.0.6 and 2.92, qBittorrent 5.1.2 and 5.0.3 (written from memory and wrong in several fields), and uTorrent 3.2.0 (its peer id was 22 bytes long); a torrent saved with a version that no longer exists moves to the latest version of the same client
- A `completed` event the tracker did not get is sent again with the next announce
- After a switch to another tracker of the torrent, that tracker first gets its own `started`
- Counters start with the first tracker answer, so no upload builds up before the tracker knows the torrent
- Every torrent of a client announces the same port, drawn once from that client's usual range and kept between runs; the torrents on one port share a single peer listener, each answering with its own peer id
- uTorrent and BitTorrent draw a new key every 10 minutes, like the real clients
- A torrent resumes where its last run stopped (rounded down to 0.01 %), so a finished download comes back as a seed
- The peer listener answers as soon as the info-hash has arrived and waits up to 5 seconds for it
- A `.torrent` file or tracker answer followed by extra bytes (such as a newline) is accepted; `name.utf-8` and `path.utf-8` are preferred when present

## 2.0.4

- Fix: a torrent started partly complete (*Already done* between 0 and 100 %) announced the whole size as `left` since 2.0.3; it now announces only what is missing

## 2.0.3

- Like a real client, a torrent that is already complete announces `downloaded=0` and `left=0`; the *Downloaded* counter only counts what is downloaded during the session, and the ratio of a complete torrent is computed from its size

## 2.0.2

- *Ctrl+O* opens the file picker to add torrents; the remaining unnamed controls are readable by screen readers
- New emulated clients: uTorrent 3.5.5, Transmission 4.0.6, Deluge 2.1.1 and qBittorrent 4.6.7; clients from before 2012, which current trackers refuse, are removed (a torrent using one falls back to the default client)
- The window cannot be smaller than 800x560; in narrow windows the navigation collapses, the toolbar keeps only icons and the details move under the list
- *Start*, *Stop*, *Announce now* and *Remove* have a menu to act on all torrents at once; the list has a right-click menu; removing a torrent asks for confirmation
- UDP trackers (`udp://`) are supported (not used while a proxy is configured, because UDP would bypass it)
- *Announce now* can be used once a minute (or the tracker's minimum interval, if longer); the button shows the remaining time
- A tracker refusing a torrent is shown in a red banner; a temporary failure stays a yellow banner with a countdown
- Updates are installed only when GitHub publishes a checksum for the release
- Several trackers of a torrent are tried in turn when one does not answer
- Unexpected errors are written to `crash.log`; a corrupt settings or torrents file is kept as a backup instead of being overwritten
- Hardening: size limits on tracker answers and update archives, invalid torrent sizes rejected, a stalled computer no longer credits hours of transfer

## 2.0.1

- Torrent details are more compact and fit the default window; the window opens less tall
- The Log page is easier to read: one compact font, aligned columns, a color and a name per torrent, highlighted warnings and errors, filters by torrent and level, search, and a *Follow* switch
- Announce messages say what was sent: type of announce, uploaded and downloaded amounts, seeders and leechers, time of the next announce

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
- Automatic updates: RatioMaster checks GitHub for a newer version at startup and, with your agreement, downloads, verifies and installs it (options in the settings, *Check for updates* in the About page)
- Self-contained build, no runtime to install
