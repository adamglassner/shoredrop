# PortHawk 5.0.0 — the Hawkline version

*Formerly ShoreDrop. Installing PortHawk 1.1.0 or later replaces an existing ShoreDrop install and keeps its settings, sites and saved passwords.*

A modern FTP, FTPS and SFTP client for **Windows, macOS and Linux** with a
dual-pane browser, transfer queue, site manager, synchronized browsing and full
light/dark themes.

- **Windows:** a native application written in Go with no third-party dependencies (the SSH/SFTP and FTP/FTPS
  protocol code, the UI toolkit, the icon and the installer are all in this repository): a single self-contained
  `PortHawk.exe` (Win32 + GDI+).
- **macOS and Linux (since 5.0.0):** the Avalonia app in `desktop/PortHawk.Desktop` (.NET 10, self-contained; SSH.NET
  for SFTP and FluentFTP for FTP/FTPS), with the same Hawkline and Classic interfaces. It reads the same
  `settings.json`, `sites.json` and `trust.json` as the native app. What's new: [CHANGELOG-desktop.md](CHANGELOG-desktop.md).

All versions share one version number and one GitHub release.

## Install on Windows

1. Run **PortHawk-Setup.exe**.
2. Keep the default location (`%LOCALAPPDATA%\Programs\PortHawk`) or choose another, and click **Install**.
   No administrator rights are needed; PortHawk installs for the current user.
3. Start PortHawk from the Start menu or the desktop shortcut.

Uninstall from **Settings › Apps › Installed apps › PortHawk › Uninstall** (or run
`Uninstall PortHawk.exe` in the install folder). Silent install/uninstall:
`PortHawk-Setup.exe /S` and `"Uninstall PortHawk.exe" /uninstall /S`.

Because the exe isn't code-signed, Windows SmartScreen may show "Windows protected
your PC" the first time; click **More info › Run anyway**. (Signing with a code-signing
certificate removes this; see below.)

## Install on macOS (macOS 11 Big Sur or later)

1. Open **PortHawk-5.0.0-macOS-arm64.dmg** (Apple Silicon) or **-macOS-x64.dmg** (Intel) and drag **PortHawk** into
   **Applications**. (The .zip files are the same app, used by the Bytehawk Studio Launcher.)
2. The app is ad-hoc signed, not notarized by Apple, so the first launch is blocked.
   Allow it once, either way:
   - **System Settings › Privacy & Security**, scroll down to "PortHawk was blocked…"
     and click **Open Anyway** (on macOS 14 or earlier you can also right-click the app
     and choose **Open**), or
   - in Terminal: `xattr -dr com.apple.quarantine /Applications/PortHawk.app`
     (use this one if macOS says the app "is damaged").
3. Saved site passwords go to your login Keychain. The first time PortHawk reads one,
   macOS may ask to allow access — choose **Always Allow**.

Settings live in `~/Library/Application Support/PortHawk`. To uninstall, drag the app to
the Trash (and delete that folder to remove settings).

## Install on Linux (x64)

- **PortHawk-5.0.0-linux-x64.AppImage:** `chmod +x` it and run it. Works on most distributions.
- **PortHawk-5.0.0-linux-x64.tar.gz:** unpack anywhere and run `PortHawk`; `install-menu-entry.sh` adds it to your
  applications menu.

Saved passwords go to your desktop keyring (GNOME Keyring or KWallet) through `secret-tool` (package `libsecret-tools`
on Debian/Ubuntu). Without it PortHawk keeps passwords only until it closes. Settings live in `~/.config/PortHawk`.

## Build for macOS and Linux (Avalonia)

With the .NET 10 SDK:

```sh
desktop/packaging/build-linux.sh 5.0.0 linux-x64     # AppImage + tar.gz in dist-desktop/
desktop/packaging/build-mac.sh 5.0.0 osx-arm64       # on a Mac: .app, .zip and .dmg (also osx-x64)
dotnet run --project desktop/PortHawk.Desktop        # run from source
```

`PortHawk --self-test results.txt [screenshots]` runs the built-in checks (CI runs it on Linux and macOS against
local FTP, FTPS and SFTP servers).

## Build on Windows

1. Install Go 1.24 or newer from https://go.dev/dl/ (needed only to build).
2. Open PowerShell in this folder and run:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```

3. The results are in `build\`:
   - `PortHawk.exe` — the app (portable; runs from anywhere)
   - `PortHawk-Setup.exe` — the installer (contains PortHawk.exe)

To build from Linux or macOS instead, run `./build.sh` (same outputs).

Optional code signing: `signtool sign /fd SHA256 /a /tr http://timestamp.digicert.com /td SHA256 build\PortHawk.exe`
before building the installer, then sign `build\PortHawk-Setup.exe` as well.

## Build the native macOS app (before 5.0.0)

The Go/AppKit Mac build is still in the repository. On a Mac (Apple Silicon) with Go 1.24+ and the Xcode Command Line Tools
(`xcode-select --install`):

```sh
./build-mac.sh
```

This writes `build/mac/PortHawk.app` (ad-hoc signed with `codesign`) and
`build/PortHawk-5.0.0-macOS-arm64.zip`.

The same script cross-compiles from Linux with clang/lld and a macOS SDK:
`MACOS_SDK=/path/to/MacOSX14.5.sdk ./build-mac.sh` (it signs with
[rcodesign](https://github.com/indygreg/apple-platform-rs) when that is on the `PATH`).

To ship without the Gatekeeper prompt, sign with a Developer ID certificate and
notarize, for example `codesign --deep --options runtime --sign "Developer ID Application: …"`
followed by `xcrun notarytool submit … --wait` and `xcrun stapler staple PortHawk.app`.

## Two interfaces

- **Hawkline** (default since 1.2.0, on every platform since 5.0.0): the Bytehawk Studio look shared with the other Hawk apps — a dark sidebar with
  New connection, site search, **Files**, **Transfers** and **Activity log** pages, your saved sites, a connection and
  transfer status card, and quick switches for the interface, light/dark mode and Settings.
- **Classic**: the original PortHawk layout with the header, menu bar and the transfer queue under the file panes.

Switch from the sidebar (**Classic interface**), **View › Hawkline / Classic Interface**, or **Settings › Appearance**.
The choice is remembered.

## Features

- **Protocols:** SFTP (SSH-2: curve25519/ECDH/DH-group14 key exchange, AES-GCM/AES-CTR,
  Ed25519/ECDSA/RSA host keys, password, keyboard-interactive and key-file login with
  OpenSSH, PEM and PuTTY .ppk keys), FTPS explicit (AUTH TLS) and implicit (port 990),
  plain FTP, passive and active modes, MLSD with Unix/DOS LIST fallback, resume (REST).
- **Quick Connect** bar (host, username, password, port, protocol) — also accepts
  `sftp://`, `ftps://`, `ftp://` and `host:port`.
- **Site Manager:** sites in folders, search, new/duplicate/rename/delete, test connection,
  per-site remote/local folders and FTP mode.
- **Dual pane:** local left, remote right; name/size/date/permissions columns, sortable,
  filter box (substring or `*.txt` wildcards), back/forward/up/refresh, typed path bar,
  Windows drives view, hidden-file toggle.
- **Transfers:** drag-and-drop between panes (and from Explorer onto the remote pane),
  right-click Upload/Download, double-click, recursive folders, queue with progress,
  speed, time left, pause, resume, cancel, retry failed, parallel connections (1–10).
- **Remote actions:** rename (inline, F2), delete (recursive), new folder, chmod with
  checkboxes or octal and optional recursion, refresh, copy URL; drag onto a folder to move.
- **Synchronized browsing:** local and remote follow each other relative to the folder pair
  active when it was switched on, with in-sync / modified / only-here badges.
- **Transfer log** with protocol traffic (passwords masked).
- **Light, dark and Follow System** themes (menu, Settings, Ctrl+T), remembered between runs;
  every text colour is checked for WCAG AA contrast in `internal/ui/theme_test.go`.
- **Security:** saved passwords go to Windows Credential Manager or the macOS Keychain
  (target / service `PortHawk/site/<id>`), never to a file. SSH host keys and FTPS certificates are verified
  and remembered, with warnings if they change. Plain FTP shows an "unencrypted" warning
  with a one-click switch to FTPS.

Settings live in `%APPDATA%\PortHawk` on Windows and `~/Library/Application Support/PortHawk`
on macOS (`settings.json`, `sites.json`, `trust.json`).

On macOS the menus are in the menu bar, the window has the standard traffic-light
buttons, icons are SF Symbols, deleted local files go to the Trash, and Control-click
opens context menus.

## Keyboard shortcuts (Windows)

| Keys | Action | Keys | Action |
|---|---|---|---|
| F5 / Ctrl+R | Refresh | Ctrl+S | Site Manager |
| Ctrl+U | Upload selected | Ctrl+Q | Quick Connect |
| Ctrl+D | Download selected | Ctrl+W | Disconnect |
| F2 | Rename | Ctrl+Shift+R | Reconnect |
| Del | Delete | Ctrl+Y | Synchronized browsing |
| F7 | New folder | Ctrl+P / Ctrl+Shift+P | Pause / resume all |
| Backspace, Alt+↑ | Up one level | Ctrl+T | Toggle light/dark |
| Alt+← / Alt+→ | Back / forward | Ctrl+H | Hidden files |
| Ctrl+L | Type a path | Ctrl+, | Settings |
| Ctrl+F | Filter | F1 | Shortcut list |

## Keyboard shortcuts (macOS)

| Keys | Action | Keys | Action |
|---|---|---|---|
| ⌘R | Refresh | ⌘S | Site Manager |
| ⌘U | Upload selected | ⌘K | Quick Connect |
| ⌘D | Download selected | ⌘E | Disconnect |
| F2 | Rename | ⇧⌘R | Reconnect |
| ⌘⌫ | Move to Trash / delete | ⌘Y | Synchronized browsing |
| ⇧⌘N | New folder | ⌘P / ⇧⌘P | Pause / resume all |
| ⌘↑ or ⌫ | Up one level | ⌘T | Toggle light/dark |
| ⌘[ / ⌘] | Back / forward | ⇧⌘. | Hidden files |
| ⇧⌘G | Type a path | ⌘, | Settings |
| ⌘F | Filter | ⌘? | Shortcut list |

## Tests

```sh
go test ./internal/ui/                   # theme contrast
# protocol + queue integration tests against local servers:
python3 testsrv/sshd.py 2222 testsrv/root testsrv/keys &        # libssh-based SSH/SFTP server
python3 testsrv/ftpd.py 2121 2990 testsrv/froot ftp.crt ftp.key & # FTP/FTPS server
SD_SSH_PORT=2222 SD_KEYDIR=testsrv/keys SD_FTP_PORT=2121 SD_FTPS_IMPLICIT_PORT=2990 go test ./internal/...
```

`tools/testftpd` is a small FTP/FTPS server (127.0.0.1 only) for trying PortHawk on Windows:
`testftpd.exe -port 2121` then connect to `ftps://127.0.0.1:2121` as `sdtest` / `sdtest-2026`.

## Layout

```
cmd/porthawk   app entry point (+ generated .syso resources)
cmd/setup       installer entry point (embeds payload/PortHawk.exe)
internal/sshc   SSH-2 client      internal/sftp  SFTP v3 client
internal/ftpc   FTP/FTPS client   internal/remote  common FS interface
internal/core   settings, sites, credentials, transfer queue, log
internal/ui     UI toolkit, windows, dialogs (shared), with *_windows.go (Win32/GDI+,
                installer UI) and *_darwin.go + mac_darwin.m (AppKit) back ends
internal/logo   logo geometry + icon rasterizer
tools/mkres     icon/manifest/version-info resource generator
tools/mkicns    macOS app icon (.icns) generator
tools/macapp    assembles and zips PortHawk.app
tools/testftpd  local FTP/FTPS test server
testsrv         integration-test servers (Python)
```
