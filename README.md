# Ampaian

Screenshots and copied images, hung on a line at the top of your screen until you need them.
For Windows 10/11. Developed by Adzim.

## Download

**[⬇ Download the latest version](https://github.com/Adzimmm/Ampaian/releases/latest)**

On the release page, open **Assets** and pick one:

| File | For |
|---|---|
| `Ampaian-Setup-<version>.exe` | **Installer (recommended).** Choose the app folder and the image folder. Uninstall from Settings > Apps. No admin needed. |
| `Ampaian-<version>-portable.exe` | One file, no install. Run it from anywhere. |

Windows 10/11, 64-bit.

### "Windows protected your PC"
The files aren't code-signed yet, so Windows SmartScreen shows a blue warning the first time:
1. Click **More info**.
2. Click **Run anyway**.

Your browser may also say the file isn't commonly downloaded: choose **Keep**.

## Using it
| To | Do |
|---|---|
| Show / hide the line | `Ctrl+Alt+P`, click the tray icon, or rest the pointer on the top edge of the main screen (only when something is hanging) |
| Hang an image | `Win+Shift+S`, `Win+PrtScn`, right-click → Copy image, or copy image files in File Explorer |
| Use an image | Drag it anywhere: the card comes off the line and follows the pointer (a pinned card stays and you drag a copy) |
| Open | Double-click |
| Keep on line | Pin button (the peg turns red) |
| Discard | ✕ button (goes to the Recycle Bin) |
| More | Right-click a card |
| Settings | Double-click the tray icon, or tray menu → Settings… |

## Settings panel
- **Storage**: the folder copied images and moved screenshots are saved to.
- **Shortcut**: click it, press a new combination. Esc cancels, Backspace removes it.
- **What hangs**: copied images, Windows screenshots, moving screenshots into your folder, extra watched folders.
- **Behaviour**: size, top-edge hover, show on new image, open at sign-in.
- **Sounds**: turn sounds on or off, preview each one, or use your own .wav/.mp3.
- **Uninstall…** (installed version only).

## Where things live
- App: chosen in the installer (default `%LocalAppData%\Programs\Ampaian`)
- Images: chosen in the installer (default `Pictures\Ampaian`). Uninstalling never deletes them.
- Settings: `%AppData%\Ampaian\settings.json`. Log for bug reports: `%AppData%\Ampaian\log.txt`

## Building (macOS or Linux)
Needs the .NET 10 SDK, Node.js and NSIS (`brew install makensis`).
```
./build.sh
```
`build/make_art.py` redraws the icon and installer art (needs Pillow).
Off Windows the .NET SDK can't put the icon into the .exe, so `build/patch-exe.mjs` does it during the build.

## Code
- `App.xaml.cs` – app brain: incoming images, de-duplication, actions, settings.
- `Watchers.cs` – folder watcher and clipboard watcher.
- `LineWindow.xaml(.cs)` – the line: cord physics, swinging cards, drag off, menus.
- `DragGhost.cs` – the card that follows the pointer while dragging.
- `SettingsWindow.xaml(.cs)` – the settings panel.
- `Tray.cs` – tray icon and menu.
- `installer/Ampaian.nsi` – installer and uninstaller.

## Test checklist
- [ ] Installer: pick app folder, pick image folder, options; finish starts Ampaian
- [ ] Copy an image in Chrome/Edge (right-click → Copy image): it hangs
- [ ] Copy an image in Photos / Discord / WhatsApp: it hangs
- [ ] Copy a file in File Explorer: nothing hangs (by design)
- [ ] `Win+Shift+S`: hangs once, not twice
- [ ] Settings: change image folder, then copy an image: saved in the new folder
- [ ] Settings: record a new shortcut; it works; Backspace removes it
- [ ] Rest pointer on the top edge: the line drops
- [ ] Drag to Desktop: card follows, file copied, card leaves the line
- [ ] Uninstall from Settings > Apps: app gone, images kept
