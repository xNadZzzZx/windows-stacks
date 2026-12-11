# Stacks for Windows

macOS-style folder **Stacks** for the Windows 11 taskbar. Pin a folder, click it, and a grid of its contents pops up right above the taskbar, with no File Explorer window.

Stacks runs quietly in the **hidden icons (^) next to the clock**, where you manage all your Stacks.

## Install

1. Go to **[Releases](../../releases/latest)** and download **`Stacks-Setup-v2.2.x.exe`**.
2. Run it. It installs Stacks for your user account (no admin rights needed) into `%LocalAppData%\Programs\Stacks for Windows`, adds it to the Start menu, and lists it under *Settings → Apps → Installed apps* so you can uninstall it like any program. You can choose whether Stacks starts with Windows and whether to add **Make a Stack** to the folder right-click menu.
   - Because the app isn't code-signed, Windows may show *"Windows protected your PC"*. Click **More info → Run anyway**.
3. Add a folder in any of these ways:
   - In Settings, click **Add Stack…**
   - **Drag folders** onto the Settings window
   - **Right-click a folder** in File Explorer → *Show more options* → **Make a Stack**

   A shortcut for the new Stack appears on your desktop.
4. Drag that shortcut onto the taskbar, then delete the desktop copy.

A portable `Stacks-v2.2.x-portable.exe` (no installer) is also on the Releases page.

### Antivirus warnings

Stacks isn't code-signed, so behavior-based antivirus (for example Bitdefender's Advanced Threat Defense) may block it. If you trust it, add `%LocalAppData%\Programs\Stacks for Windows\Stacks.exe` as an exception, and consider reporting the false positive to your antivirus vendor.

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
| **Folders** | Clicking a folder opens it **in a new popup to the right**, level with the folder you clicked (default). With **Open on hover**, just pointing at a folder opens it, no click needed (files still need a click). Earlier popups stay open, so you can go back and pick another folder. Or open folders inside the same popup, or in File Explorer |
| **Shrink** | Make the popup smaller when the folder only has a few items |
| **Icon size** | Tiny to extra large. You can also hold **Ctrl** and scroll (or press **Ctrl +** / **Ctrl −**) in the popup |

Changes apply right away. Color and icon changes also update the pinned taskbar icon.

## Updating

Download the new `Stacks-Setup` and run it. It closes the running Stacks, replaces it, and your Stacks, settings and pinned shortcuts carry over.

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
