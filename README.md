# Right Dock

A native, single-process productivity dock for the right edge of Windows. Right Dock reserves a slim strip of the desktop next to the taskbar area, keeps your files and eight focused productivity modules one click away, and gets out of the way with auto-hide.

Built with WPF on **.NET 10 (LTS)** — free and open to build, no WebView, no Electron, no background services, no network calls.

> Current release: **2.1.0** — a redesigned navy-and-mint interface, a rebuilt Focus timer with a full panel, a slim compact bar, a modern or digital-watch clock in your colour, break cycles and a ringtone that rings three times, eight modules (Dashboard, Focus, Tasks, Reminders, Notes, Quick Tools, Prompts, Smart Clipboard), local SQLite storage, a system tray icon, and reliable return from fullscreen apps.

## Highlights

- **True AppBar reservation** — the dock registers with the Windows shell (`ABM_NEW` / `QUERYPOS` / `SETPOS`), so maximized windows stop at the dock edge. When auto-hide slides the dock out, the reserved area is released.
- **Always-on-top, non-activating** — `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`; the dock never steals focus and has no taskbar button.
- **Auto-hide with edge reveal** — hover the rightmost 5 px of the screen to slide the dock in; it slides away after the cursor leaves. Fullscreen apps hide it automatically and it comes back when fullscreen ends, like the taskbar; menus and dialogs pause it.
- **Pins with icons** — add `.exe`, `.lnk`, `.bat`, `.cmd`, `.msc` and `.appref-ms` files (multi-select), launch with a left click, remove from the right-click menu. Choose from **181 built-in Lucide outline glyphs** or drop your own `*.svg` into `%APPDATA%\RightDock\icons`.
- **Icon customization** — pick a dock-wide icon size (20/26/30/34 px) in Appearance, then override the glyph, color and size of any single module from **Customize icon…** in Settings → Modules or the module's right-click menu. Overrides live in SQLite and can be reset per attribute or all at once; the Add, Settings and Close buttons keep their fixed size.
- **Eight productivity modules** — dashboard, focus timer, tasks, reminders, notes, quick tools, prompts and Smart Clipboard. Compact views sit beside the dock with an **Open full view** button in their header; the dock marks every module whose panel is open.
- **One consistent design** — a shared design system (`Modules/ModuleTheme.xaml` + `Modules/Palette.cs`) gives every window the same navy surfaces, mint accent, rounded cards, toggles, chips, inputs and slim scrollbars.
- **Smart Clipboard** — every copied text lands in a persistent history with search, pins, copy-back, per-item delete and clear-all, plus a snippet library with categories and tags. **Type** sends any entry into the last focused app character by character with a human-like rhythm (Unicode key events, never paste), with pause/resume, stop and an Escape safety net. A Ctrl + Win chord — or a configurable alternative — opens the floating panel from anywhere.
- **Saved prompts** — the Prompts module keeps reusable prompt text in SQLite. One popup lists everything saved with **Copy**, **Edit** and **Delete** per prompt; Copy puts the exact text on the clipboard, ready for any chat, editor or terminal.
- **Focus timer** — a dedicated window with a large progress ring, stop / play-pause / skip controls, a settings side panel (focus length, break length, ringtone, clock font, time colour, auto-start break, auto-start focus, start with Windows), keep-on-top pin, and a one-click **compact bar** (about 160 × 40) with a play button wrapped in a progress ring, the countdown, pin and close. The clock can use the modern font or an old **digital-watch** seven-segment face, in any of eight colours or a custom one. Focus and break alternate automatically; the window keeps its place next to the dock and remembers where you drag it.
- **System tray icon** — the green Right Dock mark sits in the notification area. Left-click brings the dock back; the right-click menu keeps the dock visible, minimizes it to the tray (releasing the reserved work area), restarts it, or exits cleanly.
- **In-app notices** — focus, break and reminder events raise a clickable card in the bottom-right corner. No Windows notification registration is required.
- **Ringtones** — the end of every focus session and break rings **three times** with the ringtone you pick: 15 tones synthesized on the device, the alarm and ring sounds that ship with Windows, or your own WAV/MP3/WMA/M4A/AAC file. Reminders ring once with their own tone.
- **Local-first data** — SQLite with WAL and versioned migrations, backup/restore as a zip archive, and a restart-safe staged restore. Nothing leaves the machine.
- **Single instance** — a second launch exits immediately; the restore flow relaunches the app with `--restart`.

## Modules

| Module | Icon | What it does |
| --- | --- | --- |
| **Dashboard** | `layout-dashboard` | Greeting with today's summary, tiles for focus, tasks, reminders, notes and prompts, a 7-day focus chart, today's tasks, upcoming reminders and recent notes. |
| **Focus** | `timer` | Focus/break timer (5–120 min focus, 1–30 min break) with a full panel, a compact bar, pause/resume, stop, skip, task linking, a 3× ringtone at every phase end, 7-day chart and session history. |
| **Tasks** | `clipboard-list` | Due dates, categories, projects, priorities, and once/daily/weekly/monthly recurrence with Today/Upcoming/Completed/All views and search. |
| **Reminders** | `bell` | One-time, daily, weekly and custom-day reminders with notes, snooze (5/10/30/60 min), history, and a single ring + notice when due. |
| **Notes** | `notebook-pen` | Quick capture, pinning, categories, search, archive/restore, and one-click conversion into a task or reminder. |
| **Quick Tools** | `wrench` | Exactly three tools: quick note, guided breathing (Box, 4-7-8, Calm, Coherent) and scheduled screen breaks. |
| **Prompts** | `sparkles` | Saved reusable prompts in a single popup: add, copy to the clipboard, edit or two-click delete, newest first, kept across restarts. |
| **Smart Clipboard** | `clipboard-list` | Clipboard history with search, pins, copy-back and clear-all; a snippet library with categories and tags; and a human-like Unicode typing engine with pause, stop and a floating panel triggered by Ctrl + Win. |

Every module can be hidden from the dock or disabled in Settings without deleting its data.

> **Upgrading from 1.x:** Habits, Medication, Health & Lifestyle, Calendar, Statistics and Learning were removed in 2.0.0. Their tables stay untouched in `rightdock.db`, so nothing is lost; check out the `1.14.0` source if you ever need them back.

## Requirements

- Windows 10 version 1809 (build 17763) or newer, or Windows 11, 64-bit.
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (free) for the published build, or publish with `-SelfContained` to bundle it.
- **To build:** .NET 10 SDK (free; 10.0.100 or newer).
- **Optional:** [Inno Setup 6](https://jrsoftware.org/isinfo.php) for building the setup executable.

## Build and run

```powershell
git clone https://github.com/xs2ilyas/RightDock-.git
cd RightDock-
dotnet build -c Release
dotnet run -c Release
```

Produce a portable, ready-to-run folder and zip (close Right Dock first — the published files are locked while it runs):

```powershell
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
publish\RightDock.exe
```

The script writes `publish\` and `dist\RightDock-<version>-win-x64.zip`. Add `-SelfContained` to bundle the runtime, or `-Installer` to compile the Inno Setup per-user installer into `dist\RightDock-<version>-setup.exe`.

## Using the dock

- **Add a pin** — click `+` at the bottom of the dock, pick one or more executables or shortcuts. Right-click a pin for **Remove from dock**, or click the pencil badge to change its icon.
- **Change the icon** — the picker offers 181 categorized icons, live search by name or category, a **This app** reset, and any SVGs you place in `%APPDATA%\RightDock\icons`.
- **Open a module** — left-click its icon; the compact view opens beside the dock, and the expand button in its header opens the full window. Clicking a notice opens the related module.
- **Prompts** — click the sparkles icon to list saved prompts. **+ New** saves a title and prompt text; **Copy** puts the prompt body on the clipboard; **Edit** reopens the prompt; **Delete** asks for a second confirming click. The list survives restarts.
- **Smart Clipboard** — click the clipboard icon, or press **Ctrl + Win** (configurable in its settings) from any app, to open the floating panel beside the pointer. History lists copied text newest first with **Copy**, **Type**, **Save** (as a snippet), **Pin** and a two-click **Delete**; **Clear all** needs a confirming click. **Type** sends an entry into the last focused app with a 1–5 s countdown and a pausable, stoppable status pill; Escape also stops. **Full manager** opens the History, Snippets and Settings tabs, where the snippet editor, categories, tags, search and typing options live.
- **Focus timer** — click the clock icon to open the timer next to the dock. **Play** starts or pauses, **Stop** ends the session (sessions under a minute are not recorded), **Skip** jumps to the break or back to focus. The gear opens the settings side panel, where **Clock font** switches between Modern and Digital watch and **Time color** offers eight swatches plus **+** for any colour. The pin keeps the window on top; the minimize button switches to the compact bar (double-click the bar, or click the dock's clock icon, to expand again). Drag either view by its body. Esc hides the window and Space toggles play/pause. **History ›** opens the full view with the 7-day chart, linked task and session history.
- **Tray icon** — left-click the Right Dock icon in the notification area to bring the dock back. Right-click for **Open Right Dock**, **Minimize to tray** (releases the reserved work area until restored), **Restart Right Dock** and **Exit Right Dock**.
- **Auto-hide** — hover the right edge of the screen to reveal the dock. Turn it off in Settings → General if you prefer it always visible.
- **Settings** — click the gear. Six pages: **General** (auto-hide), **Appearance** (icon color presets, rainbow swatch, native color picker, icon size), **Modules** (enable/hide, per-module icon), **Notifications** (notices plus the focus & break ringtone and the reminder sound), **Data** (database info, backup, restore, integrity check) and **Startup** (run at Windows sign-in).

## Ringtones

Pick the focus & break ringtone in the Focus window's settings panel (gear) or in **Settings → Notifications → Sounds**; both show the same list:

- **Ringtones** — 15 tones generated on the device: Classic Bell, Soft Chime, Glass Bell, Marimba, Temple Bowl, Digital Chime, Harp Pluck, Music Box, Deep Resonant, Bright Bell, Rising Chime (default), Doorbell, Digital Alarm, Kalimba and Sunrise.
- **Windows sounds** — Alarm 1–10 and Ring 1–10 from `C:\Windows\Media`, when present.
- **Your sound** — **Browse…** accepts a WAV, MP3, WMA, M4A or AAC file. Right Dock remembers its path; if the file is later moved or deleted the default tone is used.
- **Silent** turns the ringtone off.

When a focus session or a break ends, the ringtone rings **three times** (each ring is capped at 6 seconds, with a short gap) — even while notifications are off, because the timer is something you explicitly started. Click **Silence** under the timer (or the play button next to the ringtone picker) to stop it early. Reminders ring **once** with their own tone and follow the notifications switch. Sounds play on the Windows default output device.

## Data and privacy

All data stays under `%APPDATA%\RightDock`:

| Path | Contents |
| --- | --- |
| `rightdock.db` | SQLite database (WAL mode) with all module data |
| `pins.json` | Pinned shortcuts and their icons |
| `settings.json` | Auto-hide, icon color and size, notifications, ringtones, focus/break lengths, auto-start options, clock font and colour, timer window position and pin |
| `icons\` | Optional custom SVG icons |
| `backups\` | Zip backups and pre-restore safety copies |
| `logs\` | Append-only UTC logs, rotated at 1 MB |
| `restore-staging\`, `restore.pending` | Short-lived restore state |

There is no telemetry, no account, and no network access anywhere in the application.
Clipboard history and snippet text stay in `rightdock.db`; their contents are never written to the log.

**Backup** creates one zip with the database, pins, settings and custom icons. **Restore** validates the archive, keeps a safety copy of the current database, stages the files, and restarts Right Dock with `--restart` to apply them. Safely stop the app from Settings instead of killing the process.

## Project structure

```
RightDock/
├─ App.xaml(.cs)              Application bootstrap, single instance, --restart
├─ MainWindow.xaml(.cs)       Dock surface, pins, auto-hide, popup positioning
├─ TrayIcon.cs                Notification-area icon and menu (open, minimize, restart, exit)
├─ AppBarDock.cs              AppBar registration and work-area reservation
├─ AppSettings.cs             settings.json load/save with validation
├─ PinStore.cs                pins.json load/save
├─ IconCatalog.cs             Built-in Lucide geometry catalog
├─ IconRepository.cs          Built-in + custom SVG geometry resolution
├─ IconPickerWindow.xaml(.cs) 440×640 icon picker
├─ SettingsWindow.xaml(.cs)   Six-page settings popup
├─ StartupRegistration.cs     HKCU Run entry for run-at-startup
├─ DockServices.cs            Composition root (settings, data, scheduler, …)
├─ Data/                      SQLite database, stores, backup/restore service
├─ Services/                  Scheduler, notices, logging, tone synthesis, ringtone catalog and playback
├─ Modules/                   Module manager, popup host, shared theme and palette, eight modules
├─ Resources/                 App icon and shared assets
├─ installer/RightDock.iss    Inno Setup 6 per-user installer script
└─ tools/                     Publish, UIA testing, profiling, stress, icon helpers
```

## Architecture

- **One process, one window hierarchy.** `App` builds `DockServices`, which owns settings, the SQLite database, the scheduler, notifications, the sound service and the module manager. Everything is disposed on exit.
- **Modules are plugins in-process.** `IProductivityModule` / `ProductivityModule` define identity and lifecycle (`Initialize`, `Activate`, `Deactivate`) plus factories for the compact view, expanded view and settings view. Modules are registered in `ModuleManager` and lazily initialized when enabled or opened.
- **Scheduling is timer-based and idle-friendly.** The scheduler holds one key per pending item and does no work when nothing is due. Module timers only exist while a view is loaded or a session is running.
- **Storage is SQLite with migrations.** `PRAGMA user_version` drives schema upgrades; `PRAGMA foreign_keys=ON`, WAL and a busy timeout keep concurrent module access safe.
- **No placeholder controls.** Every button in the app performs a real, tested action.

More detail:

- [PROJECT_ARCHITECTURE.md](PROJECT_ARCHITECTURE.md) — layering, data model, OS-event handling, resource baselines and module contracts.
- [IMPLEMENTATION_PROGRESS.md](IMPLEMENTATION_PROGRESS.md) — phase-by-phase implementation notes, verification evidence and limitations.
- [CHANGELOG.md](CHANGELOG.md) — per-release Added/Changed/Fixed/Verified entries.

## Performance

Right Dock is designed to stay small while idle. Measured on Windows 11 (2560×1600 @125 %, except where noted):

| Build | Working set | Private | CPU | Handles / threads |
| --- | --- | --- | --- | --- |
| 1.4.0 (four modules) | ~123 MB | ~71 MB | 0 % over 30 s | — |
| 1.8.0 (stress run) | 150.4 MB | 98.9 MB | 0.016 s over 10 s | 476 / 9 |
| 1.9.0 (twelve modules, idle) | 109.0 MB | 62.2 MB | 0.016 s over 10 s | 463 / 17 |
| 1.10.0 (twelve modules + mini timer, idle) | 108.6 MB | 61.0 MB | 0.016 s over 10 s | 420 / 13 |
| 1.11.0 (twelve modules + mini timer + tray icon, idle) | 119.8 MB | 69.9 MB | 0.016 s over 10 s | 409 / 13 |
| 1.11.1 (fullscreen recovery fix, idle) | 117.0 MB | 63.4 MB | 0.016 s over 10 s | 436 / 10 |
| 1.12.0 (module icon customization, idle) | 119.3 MB | 69.3 MB | 0.016 s over 10 s | 442 / 15 |
| 1.13.0 (thirteen modules incl. Prompts, idle; 1920×1200) | 131.2 MB | 67.1 MB | 0.016 s over 10 s | 560 / 14 |
| 1.14.0 (fourteen modules incl. Smart Clipboard, idle) | 121.8 MB | 64.6 MB | 0.031 s over 30 s | 499 / 15 |
| 2.0.0 (eight modules, .NET 10) | not yet measured | | | |

A 27-cycle UI stress run across all modules plateaued at roughly 111 MB private / 163 MB working set with flat handle, GDI and USER counts, confirming popups are reclaimed.

## Development tools

| Script | Purpose |
| --- | --- |
| `tools\publish.ps1` | Publish win-x64, create the portable zip, optionally build the installer. |
| `tools\ui.ps1` | UI Automation driver: list windows, screenshot, dump elements, invoke/click/right-click/set/select, send keys. |
| `tools\measure.ps1` | Sample CPU, working set, private bytes, handles and threads. |
| `tools\stress-ui.ps1` | Repeated open/close cycles across modules for leak checks. |
| `tools\watch-toast.ps1` | Wait for a toast window, capture it, optionally click it. |
| `tools\close-dock.ps1` | Gracefully close a running instance. |
| `tools\simulate-fullscreen.ps1` | Post the AppBar fullscreen notification (`-State on\|off`) to test dock suppression without a video player. |
| `tools\make-icon.ps1`, `tools\make-tray-icon.ps1`, `tools\gen-icons.js` | Regenerate the application icon, the green tray icon and the built-in icon catalog. |

## Version history

| Version | Scope |
| --- | --- |
| 1.0.0 | Dock shell, AppBar reservation, pins |
| 1.1.0 | Auto-hide and edge reveal, 181-icon set, icon picker |
| 1.2.0 | Settings popup (auto-hide, icon color, startup) |
| 1.3.0 | Modules, SQLite, scheduler, notifications |
| 1.4.0 | Focus, Tasks, Reminders, Notes |
| 1.5.0 | Habits, Medication, Health & Lifestyle |
| 1.6.0 | Dashboard, Calendar, Statistics, Notes manager |
| 1.7.0 | Quick Tools, Learning |
| 1.8.0 | Hardening: backup/restore, OS-event handling, installer, profiling |
| 1.9.0 | Bell sounds for focus completion and reminders |
| 1.10.0 | Draggable focus mini timer with pin, close and saved placement |
| 1.11.0 | System tray icon with open, minimize, restart and exit |
| 1.11.1 | Fullscreen recovery: dock returns after fullscreen videos, never overlaps them |
| 1.12.0 | Dock-wide icon size plus per-module icon, color and size overrides |
| 1.13.0 | Prompts module: save, copy, edit and delete reusable prompt text |
| 1.14.0 | Smart Clipboard: clipboard history, snippets, human-like Unicode typing, Ctrl + Win panel |
| 2.0.0 | .NET 10, full visual redesign, new Focus timer with compact bar and 3× ringtones, six modules retired |
| 2.1.0 | Green tray icon, cleaner dock top, half-size compact timer, digital-watch clock font and time colour |

## Known limitations

- Ringtones play through the default output device only; the app does not choose a device.
- Focus, break and reminder alerts appear as in-app notices while Right Dock is running; there is no Windows toast/notification fallback when the app is closed.
- The dock targets the primary monitor on the right edge; it is not a multi-monitor-per-dock app.
- Module icons support individual glyph, color and size overrides; pinned apps follow the dock-wide icon size and color (a pin's glyph can still be changed from its menu).
- Prompts copy to the clipboard only; Right Dock does not paste into the focused app. Prompt search, tags and folders are not implemented yet.
- Smart Clipboard monitors **text** copies only; images, files and rich clipboard formats are ignored, and whitespace-only or repeated consecutive copies are skipped by design.
- The typing engine uses `SendInput`, so Windows integrity levels apply: Right Dock cannot type into a window that runs elevated unless Right Dock itself runs elevated. If the target window loses focus mid-job, typing stops with a visible error rather than continuing into another app.
- Published builds are win-x64 only.
- The installer requires Inno Setup 6 to build; it is not committed as a binary.

## Third-party notices

Bundled icons and dependencies are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md): Lucide (ISC), Feather (MIT), Microsoft.Data.Sqlite (MIT) and SQLite (public domain). The built-in ringtones are synthesized by the application itself; Windows sounds are read from the local Windows installation and are not redistributed.

## License

No license file is currently included in this repository. Until one is added, the source is provided for viewing and personal use only; third-party assets remain under their own licenses listed above.