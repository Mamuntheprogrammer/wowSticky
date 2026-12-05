# WowSticky

**A sticky-note app that follows folders in Windows Explorer.**

WowSticky lives in your system tray and automatically shows notes for whichever folder you're currently browsing in Explorer. Switch to a different folder and its notes appear; switch away and they hide. Notes feel native and stay fast, with colored note bodies on standard Windows chrome.

---

## Demo

[![WowSticky Demo](https://img.shields.io/badge/Watch-Demo-blue?style=for-the-badge)](https://github.com/Mamuntheprogrammer/WowSticky)

> Download the latest installer from the [Releases](https://github.com/Mamuntheprogrammer/WowSticky/releases) page.

---

## Features

| Feature | Description |
|---|---|
| **Folder-Aware** | Notes are linked to folders; switch folders in Explorer and notes follow |
| **System Tray** | Runs quietly in the notification area; right-click for every control |
| **Native Chrome** | Notes use standard Windows title and footer bars around a colored body |
| **Drag & Resize** | Drag the top strip or footer to move; grab any edge or corner to resize |
| **Pin & Lock** | Pin to lock position, Lock to make notes read-only |
| **One-Click Colors** | 🎨 opens a picker with all 9 note colors — no cycling |
| **Transparency** | Same picker has a slider to make the note body see-through |
| **Font Size** | Adjust text size from 12 to 24, from the footer or right-click menu |
| **Always on Top** | Toggle per-note always-on-top |
| **Auto-Save** | Content, color, size, and position save automatically |
| **Global Hotkey** | `Ctrl+Shift+W` to show/hide all notes instantly |
| **Search** | Search titles and text across every folder's notes |
| **Trash** | Deleted notes go to Trash and can be restored or removed forever |
| **Explorer Menu** | Right-click a folder and choose **Create WowSticky note** |
| **Reminders** | Per-note reminders with date, time, and repeat options |
| **Notification Popup** | Full-screen reminder popup with ringing sound and note content |
| **Settings** | Startup toggle, tutorial replay, and reset options |
| **Tutorial** | Ten-step walkthrough on first run (skippable) |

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

- Windows 10 (64-bit) or Windows 11
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) (x64)

### Installer

1. Download `WowSticky-Setup-2.1.exe` from the [Releases](https://github.com/Mamuntheprogrammer/WowSticky/releases) page
2. Run the installer
3. WowSticky starts automatically and adds itself to Windows startup

### Portable

Download `WowSticky.exe` from `publish/` and run it directly (requires the .NET 10 Desktop Runtime).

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

```bash
# Clone
git clone https://github.com/Mamuntheprogrammer/WowSticky.git
cd WowSticky

# Build
dotnet build -c Release

# Publish for the installer (framework-dependent, single file)
dotnet publish -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:ReadyToRun=true -o publish

# Or publish self-contained so no runtime is needed
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:ReadyToRun=true -o publish

# Compile installer (requires Inno Setup 6)
iscc installer.iss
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
