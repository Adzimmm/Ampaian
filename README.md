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
| Hang text or a link | Turn on **Copied text** / **Copied links** in Settings (or tray → Hang what you copy), then copy it |
| Hang any file | Right-click it in File Explorer → **Send to → Hang on Ampaian** (installed version) |
| Use a card | Drag it anywhere: the card comes off the line and follows the pointer (a pinned card stays and you drag a copy) |
| Use a note or link | Drag it into any text box or search bar to type it there, or onto the desktop or a folder to save it as a file |
| Pick several | Ctrl-click or Shift-click cards, then drag them together or right-click. `Ctrl+A` picks all |
| Search | Open the line with the shortcut and just start typing (or `Ctrl+F`) |
| Look closer | Hover a card (it zooms), press `Space` or right-click → Quick Look. Actual Size shows every pixel |
| Open | Double-click, or `Enter` |
| Keep on line | Pin button (the peg turns red) |
| Discard | ✕ button (images go to the Recycle Bin) |
| Undo a take down | `Ctrl+Z`, or tray → Hang back / Hang everything back |
| More | Right-click a card |
| Settings | Double-click the tray icon, or tray menu → Settings… |

## Settings panel
- **Storage**: the folder copied images and moved screenshots are saved to.
- **Shortcut**: click it, press a new combination. Esc cancels, Backspace removes it.
- **What hangs**: copied images, text and links, Windows screenshots (and copying each one to the clipboard), moving screenshots into your folder, extra watched folders.
- **Behaviour**: size, where on the top edge the line comes down (whole edge, middle, small middle, a corner, or nowhere) and how long to wait, zoom on hover, show on new card, how many cards the line keeps (1 to 100) and what happens to the oldest when it's full, open at sign-in.
- **Sounds**: turn sounds on or off, preview each one, or use your own .wav/.mp3.
- **Uninstall…** (installed version only).

## Where things live
- App: chosen in the installer (default `%LocalAppData%\Programs\Ampaian`)
- Images: chosen in the installer (default `Pictures\Ampaian`). Uninstalling never deletes them.
- Copied text and links: `%AppData%\Ampaian\Notes` (removed when you discard them)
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
- `Notes.cs` – copied text and links: saved as small files and drawn as cards.
- `Preview.cs` – the Quick Look window.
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
