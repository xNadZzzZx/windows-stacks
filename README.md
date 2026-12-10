# Stacks for Windows

macOS-style folder **Stacks** for the Windows 11 taskbar. Pin a folder, click it, and a grid of its contents pops up right above the taskbar, with no File Explorer window.

Stacks runs quietly in the **hidden icons (^) next to the clock**, where you manage all your Stacks.

## Install

1. Go to **[Releases](../../releases/latest)** and download `Stacks-v2.1.x.exe` (about 100 KB). The version number is in the file name, the Settings title bar and the tray menu.
2. Double-click it and choose **Yes** to install. Stacks copies itself to `%LocalAppData%\Programs\Stacks` so it stays fast, even if you downloaded it into OneDrive.
3. If Windows shows a warning first: *"Windows protected your PC"* appears because the app isn't code-signed. Click **More info → Run anyway**.
4. Add a folder in any of these ways:
   - In Settings, click **Add Stack…**
   - **Drag folders** onto the Settings window (or onto the exe)
   - **Right-click a folder** in File Explorer → *Show more options* → **Make a Stack**

   A shortcut for the new Stack appears on your desktop.
5. Drag that shortcut onto the taskbar, then delete the desktop copy.

## Per-Stack settings

Open Settings from the tray icon (or by running `Stacks.exe` again). Each Stack has its own:

| Setting | What it does |
|---|---|
| **Name** | Title shown at the top of the popup |
| **Sort** | Alphabetical (folders first) or newest first |
| **View as** | **Grid** (big icons), **List** (details: icon, name, date and size in rows), or **Automatic** (grid when everything fits, list when there are more items) |
| **Color** | 10 preset colors, any color from the color picker, or type a color code like `#3B82F6` |
| **Icon** | A symbol on the folder (Downloads, Documents, Pictures, Music, Videos, Code, Work, Games, Cloud, Home, Star, Heart), or **your own icon** (.ico, .png, .jpg or an .exe's icon) |
| **Width** | How many columns wide the popup is |
| **Height** | How many rows tall before it scrolls |
| **Folders** | Clicking a folder opens it inside the same popup, **in a new popup next to it** (like nested Stacks on a Mac), or in File Explorer |
| **Shrink** | Make the popup smaller when the folder only has a few items |
| **Icon size** | Small, medium or large icons in the grid |

Changes apply right away. Color and icon changes also update the pinned taskbar icon.

## Updating

Download the new version and double-click it, then choose **Yes** to install. It replaces the old version, and your Stacks, settings and pinned shortcuts carry over.

## Using it

- **Resize** a popup by dragging any edge or the bottom-right corner. Each Stack remembers its size.
- **Click** a pinned Stack to open the grid. Click it again, press **Esc**, or click elsewhere to close it.
- **Click a file** to open it. **Click a subfolder** to browse into it (◀ arrow, Backspace, or mouse back button to go back). **Ctrl+click** opens a folder in File Explorer.
- **Drag** items out into other apps, emails or folders.
- **Right-click** an item: Open, Show in File Explorer, Copy path.
- Click **•••** in the popup (or right-click an empty spot) to switch **Sort by** and **View content as** right there, like the Mac's Dock folder menu.
- **Arrow keys + Enter** work. **Win+&lt;number&gt;** opens the Stack at that taskbar position.
- The **tray icon** lists all your Stacks, so you can open them from there too.
- Photos, videos and PDFs show thumbnails. Follows light/dark mode, with Windows 11 rounded corners.

Settings are stored in `%AppData%\Stacks\config.ini`. "Start Stacks with Windows" can be turned off in Settings.

## Build it yourself

No SDK needed, because Windows already includes the compiler. Clone the repo and double-click `build.bat`. Every push to `main` is also built by GitHub Actions and published as a release.
