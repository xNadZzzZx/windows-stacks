# Stacks for Windows

macOS-style folder **Stacks** for the Windows 11 taskbar. Pin a folder, click it, and a grid of its contents pops up right above the taskbar — no File Explorer window.

## Install

1. Go to **[Releases](../../releases/latest)** and download `Stacks.exe`.
2. Put it somewhere permanent, e.g. `C:\Tools\Stacks\Stacks.exe` (your taskbar shortcuts will point here, so don't move it later).
3. Double-click it. Windows may show *"Windows protected your PC"* because the app isn't code-signed — click **More info → Run anyway**.
4. Pick a folder (e.g. Downloads) and a sort order. A **"Downloads Stack"** shortcut appears on your desktop.
5. Drag that shortcut onto the taskbar (or right-click → *Show more options* → *Pin to taskbar*), then delete the desktop copy.

Run `Stacks.exe` again any time to make another Stack — each one pins as its own taskbar icon.

## Using it

- **Click** the pinned icon to open the grid; click it again, press **Esc**, or click elsewhere to close.
- **Click a file** to open it. **Click a subfolder** to browse into it (◀ arrow, Backspace, or mouse back button to go back). **Ctrl+click** opens a folder in File Explorer.
- **Drag** items out into other apps, emails or folders.
- **Right-click** an item: Open, Show in File Explorer, Copy path.
- **Arrow keys + Enter** work, and **Win+&lt;number&gt;** opens the Stack at that taskbar position.
- Photos, videos and PDFs show thumbnails. Follows light/dark mode, with Windows 11 rounded corners.

## Tweaks

- **Change a Stack's icon:** right-click the pinned icon → right-click the Stack's name → Properties → Change Icon.
- **Change sorting:** in the same Properties window, add or remove ` --sort date` at the end of *Target*.
- **Command line:** `Stacks.exe "C:\Some\Folder" [--sort date]` · `Stacks.exe --create "C:\Some\Folder"`

## Build it yourself

No SDK needed — Windows already includes the compiler. Clone the repo and double-click `build.bat`, which produces `Stacks.exe`. Every push to `main` is also built automatically by GitHub Actions and published as a release.
