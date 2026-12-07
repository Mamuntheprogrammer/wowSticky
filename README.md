# WowSticky

**A sticky-note app that follows folders in Windows Explorer.**

WowSticky lives in your system tray and automatically shows notes for whichever folder you're currently browsing in Explorer. Switch to a different folder and its notes appear; switch away and they hide. Desktop notes are the exception: they stay on screen even when you switch to another app, and you can create one from the tray without opening Explorer. Notes feel native and stay fast, with colored note bodies on standard Windows chrome.

---

## Demo

[![WowSticky Demo](https://img.shields.io/badge/Watch-Demo-blue?style=for-the-badge)](https://github.com/Mamuntheprogrammer/WowSticky)

> Download the latest installer from the [Releases](https://github.com/Mamuntheprogrammer/WowSticky/releases) page.

---

## Features

| Feature | Description |
|---|---|
| **Folder-Aware Notes** | Notes are linked to folders; switch folders in Explorer and that folder's notes follow |
| **Fresh-Install Note** | After the tutorial, one empty note opens in the folder you were already using |
| **System Tray** | Runs quietly in the notification area: left-click shows notes, double-click searches, right-click for every control |
| **Tray Status** | The tray menu shows the active folder and the number of notes in Trash |
| **New Note Here** | Create a note for the current Explorer folder from the tray menu |
| **Desktop Notes** | Create a note on the Desktop from the tray without opening Explorer; Desktop notes stay visible while no folder is open and hide when you switch to another folder |
| **Show / Hide** | One tray item flips between **Show Notes** and **Hide Notes**; the global hotkey toggles too |
| **Native Chrome** | Standard Windows title and footer bars around a colored note body |
| **Drag & Resize** | Drag the title strip or footer to move; grab any edge or corner to resize |
| **Pin & Lock** | Pin locks the note's position; Lock makes the title and body read-only |
| **Always on Top** | Notes stay above other windows by default; toggle it per note from the right-click menu |
| **Hide & Restore** | Minimize or close a note to hide it, then bring notes back from the tray or hotkey |
| **9 Note Colors** | Off-white, yellow, green, blue, pink, purple, orange, teal, and red |
| **8 Text Colors** | Black (default), dark gray, blue, green, red, purple, white, and brown |
| **Transparency** | Slider plus solid, slight, light, and glass presets |
| **Font Size** | Adjust from 12 to 24 pt in the footer or right-click menu |
| **Auto-Save** | Title, text, color, text color, opacity, font size, position, and size save automatically |
| **Duplicate Note** | Clone a note, including its text and colors |
| **Copy All Text** | Copy the whole note to the clipboard in one action |
| **Export as Image** | Save just the colored note body as a PNG with a subtle WowSticky stamp |
| **Search Everywhere** | Search titles and body text across every folder; open or delete results from the window |
| **Delete Confirmation** | Deleting a note from the note footer or Search asks first, then moves it to Trash so it can be restored |
| **Trash & Restore** | Restore notes, delete one forever, or empty the whole Trash |
| **Reminders** | Per-note date and time reminders with once, daily, monthly, and first/last-day repeats |
| **Reminder Popup** | Centered popup with the note's title, text, folder, color theme, and a ringing sound |
| **Explorer Menu** | Right-click a folder, folder background, or the desktop and choose **Create WowSticky note** |
| **Settings Anywhere** | Gear button in the note footer, or Settings from the tray |
| **Startup Option** | Optional launch with Windows, running quietly in the tray |
| **Local Data** | Notes stay on your PC in a local SQLite database; open the folder from the tray |
| **Single Instance** | Launching again opens Search in the running app instead of starting a second copy |
| **Tutorial** | Ten-step walkthrough on first run, skippable and replayable from Settings |
| **Installer Options** | Small online or offline setup, per-user with no admin rights, optional desktop icon and startup entry |

### Quick reference

| Action | How |
|---|---|
| Show or hide all notes | `Ctrl+Shift+W` (falls back to `Ctrl+Alt+W` if taken) |
| Show notes | Left-click the tray icon, or tray menu → **Show Notes** |
| Hide notes | Tray menu → **Hide Notes** (the same item flips its label) |
| Search notes | Double-click the tray icon, or tray menu → **Search Notes…** |
| New note for the current folder | Tray menu → **New Note Here** |
| New note on the Desktop | Tray menu → **New Desktop Note** (works without Explorer) |
| Note menu | Right-click a note |
| Search results | `Enter` opens, `↑` / `↓` moves, `Esc` closes |
| Delete from Search | Select a result, then click **Delete** or press `Delete` |
| Hide a note | Minimize or close button on the note |

### Where your notes live

All notes are stored locally in `%LOCALAPPDATA%\WowSticky`. Use **Open Data Folder** in the tray or Settings to see the SQLite database and logs. Nothing is uploaded.

---

## Reminders

Each note can have a reminder with flexible scheduling:

- Click the 🔔 button in the note's title bar to open the reminder panel
- Set a **date**, **time** (hour, minute, AM/PM), and **repeat type**:

| Repeat Type | Behavior |
|---|---|
| **Once** | Fires once at the specified date & time |
| **Daily** | Fires every day at the set time |
| **Monthly (same day)** | Fires on the same day every month |
| **First Day of Month** | Fires on the 1st of every month |
| **Last Day of Month** | Fires on the last day of every month |

When a reminder fires:

- A **popup window** appears centered on screen showing the note's title, content, and source folder
- A **ringing sound** alternates until dismissed
- The popup uses the note's color theme for the header
- Click **Dismiss** to stop the ringing and close the popup

Reminders persist across app restarts and work even when notes are hidden.

## Tutorial

On first launch, WowSticky shows a 10-step tutorial covering:

1. **Folder-Aware Notes** — how notes follow folders
2. **System Tray** — the control center
3. **Pin & Lock** — position and edit locking
4. **Colors & Transparency** — the color picker and transparency slider
5. **Drag & Resize** — window management
6. **Auto-Save** — persistence
7. **Keyboard Shortcut** — `Ctrl+Shift+W`
8. **Search Everywhere** — find notes across folders
9. **Reminders** — never miss a note
10. **Trash & Restore** — safe deletion

The tutorial can be skipped at any time and replayed from Settings.

---

## Download & Install

### Requirements

- Windows 10 version 2004 (64-bit) or Windows 11
- No separate .NET install. The small installer downloads the .NET 10 Desktop Runtime automatically when it is missing.

### Small installer (about 4 MB)

1. Download `WowSticky-Setup-2.2.exe` from the [Releases](https://github.com/Mamuntheprogrammer/WowSticky/releases) page
2. Run the installer (per-user, no administrator rights needed)
3. It downloads the .NET 10 runtime on the first install only, then starts WowSticky
4. The installer adds a Start menu shortcut, a desktop shortcut (selected by default), and an optional startup entry
5. On a fresh install, the tutorial opens first; closing it leaves one empty note in the folder you were using

This installer needs an internet connection the first time. If the target PC is offline, use the offline installer below.

### Offline installer (about 50 MB)

Download `WowSticky-Setup-2.2-Offline.exe` instead. It contains the .NET runtime, so it installs without downloading anything.

### Portable

The self-contained `publish/` folder from the offline build can be copied to another PC and run directly; nothing needs to be installed. The small build's `publish-fd/` folder needs a .NET 10 Desktop Runtime.

---

## Developer Info

Access the About dialog from the system tray menu:

- **Developer:** Md. Abdullah Al Mamun
- **Email:** a.a.mamunbu@gmail.com
- **LinkedIn:** [linkedin.com/in/mamuntheprogrammer](https://www.linkedin.com/in/mamuntheprogrammer)
- **GitHub:** [github.com/Mamuntheprogrammer](https://github.com/Mamuntheprogrammer)

The About dialog includes clickable links and a **Copy** button for the email address.

---

## Build from Source

```powershell
# Clone
git clone https://github.com/Mamuntheprogrammer/WowSticky.git
cd WowSticky

# Build
dotnet build -c Release

# Small/online installer payload (framework-dependent, about 3 MB)
dotnet publish -c Release -r win-x64 --self-contained false -o publish-fd

# Offline installer payload (self-contained, about 157 MB before compression)
dotnet publish -c Release -r win-x64 --self-contained true -o publish `
  -p:PublishReadyToRun=false

# Tiny launcher used by the small installer
New-Item -ItemType Directory -Force installer\launcher | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" `
  /nologo /target:winexe /platform:x64 /optimize+ /win32icon:app.ico `
  /out:installer\launcher\WowStickyLauncher.exe tools\launcher\WowStickyLauncher.cs

# Compile installers (requires Inno Setup 6)
iscc installer.iss
iscc installer-offline.iss
```

**Tech Stack:** .NET 10, WPF, Windows Forms (tray), SQLite (Microsoft.Data.Sqlite), Inno Setup 6.

---

## Contributing

Contributions, issues, and feature requests are welcome!

- **Found a bug?** [Open an issue](https://github.com/Mamuntheprogrammer/WowSticky/issues)
- **Want a feature?** Start a discussion or open a pull request
- **Ideas for improvement:** All suggestions welcome

Feel free to fork the repo, make changes, and submit a pull request. Whether it's a bug fix, a new feature, UI polish, or documentation every contribution helps.

---

## License

This project is open source. Feel free to use, modify, and distribute.
