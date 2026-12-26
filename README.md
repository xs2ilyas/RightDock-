# Right Dock

**Version 2.6.0** · Windows 10 (1809+) and Windows 11 · .NET 10 · free, local-only, no account

Right Dock is a slim dock for the right or left edge of your screen. It keeps your apps and eight
productivity modules one click away, reserves its own strip of the desktop so windows never
cover it, and slides out of the way with auto-hide. Everything is stored on your PC.

## What's new in 2.6.0

- **Ctrl + Win types** — press and let go of **Ctrl + Win**, and Right Dock types the last
  copied text where your cursor is, with the progress in the pill. It used to open the
  clipboard panel; that still opens from the dock.
- **Safer typing** — Windows shortcuts that begin with Ctrl + Win, such as Ctrl + Win + ←, no
  longer set it off, and typing waits while you hold Ctrl, Shift, Alt or the Windows key.

New in 2.5.0: **Trace** on the clipboard pill, and at most two lines of text in it. New in
2.4.0: a color for every module or one for all, and a calmer clipboard pill. New in 2.3.0: Quick
add, copying text from the screen, focus time per task, blanks in prompts and snippets, your
own dock order, side and screen, and a daily automatic backup.

The full history is in [CHANGELOG.md](CHANGELOG.md).

## Try it before you release it

You need the free [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

1. **Close any copy that's already running.** Right-click the green Right Dock icon in the
   notification area (it may be under the **^** arrow) and choose **Exit Right Dock**. Only
   one copy runs at a time; a second one closes straight away.
2. **Start it from the project folder:**

   ```powershell
   cd "D:\Quder Test\RightDock"
   dotnet run -c Release
   ```

   The dock appears on the edge you chose, the right one at first. The terminal stays busy while the app runs; exit
   from the tray icon to get it back.
3. **Or build once and double-click:**

   ```powershell
   dotnet build -c Release
   .\bin\Release\net10.0-windows\RightDock.exe
   ```

The test copy uses your normal data in `%APPDATA%\RightDock` (tasks, notes, settings and
so on). To be safe, make a backup first in **Settings → Data → Create backup…**.

Run the automated checks with:

```powershell
dotnet run --project tests\RightDock.Tests\RightDock.Tests.csproj
```

## Build a release

Close Right Dock first, then:

```powershell
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

This writes a ready-to-run `publish\` folder and `dist\RightDock-2.6.0-win-x64.zip`.

- Add `-SelfContained` to bundle .NET, so the target PC needs nothing installed.
- Add `-Installer` to also build `dist\RightDock-2.6.0-setup.exe` (needs the free
  [Inno Setup 6](https://jrsoftware.org/isinfo.php)).

Without `-SelfContained`, the PC that runs it needs the free
[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).

## Modules

| Module | What it does |
| --- | --- |
| **Dashboard** | Today at a glance: focus time, tasks, reminders, notes and prompts, a 7-day focus chart and what's coming up. |
| **Focus** | Focus/break timer with a full panel and a compact bar, three rings at the end of every focus and break, session history and screen break reminders. |
| **Tasks** | Due dates, categories, projects, priorities, repeating tasks and a focus button with the time spent, with Today / Upcoming / Completed / All views and search. |
| **Reminders** | One-time, daily, weekly and custom-day reminders with snooze and history. |
| **Notes** | Quick capture, pins, categories, search, archive, and one-click conversion into a task or reminder. |
| **Quick Tools** | Copy text from anything on the screen, and guided breathing (Box, 4-7-8, Calm, Coherent). |
| **Prompts** | Save reusable prompt text with blanks to fill in; search, copy or type it into any app. |
| **Smart Clipboard** | Clipboard history with search and pins, a snippet library, human-like typing into any app and an optional pill for the last copied text. Ctrl + Win types that text anywhere. |

Any module can be hidden or turned off in **Settings → Modules** without losing its data.

Every module has its own color. Change one, or use one color for all of them, in
**Settings → Appearance → Module colors**. A color too dark to read is made lighter, and a
break in the Focus timer always has a different color than focus time.

## Focus timer

Click the timer icon on the dock.

- **Play** starts or pauses, **Stop** ends the session (under a minute isn't recorded),
  **Skip** jumps to the break or back to focus. Space toggles play/pause; Esc hides it.
- The **gear** opens the settings panel: focus length (5–120 min), break length
  (1–30 min), ringtone, **Clock font**, **Time color**, **Compact bar** (Horizontal or
  Vertical), the message when time is up, and start with Windows.
- **When time is up**, a message offers **Start break** or **Start focus session**, and the
  next session waits for your click. Turn the message off to get a short notice instead;
  then breaks and focus sessions can start automatically.
- The **pin** keeps the timer on top. The **minimize** button switches to the compact bar;
  drag either view to move it, and Right Dock remembers where you put it.
- **Ringtones:** 15 built-in tones, the Alarm and Ring sounds that come with Windows, your
  own WAV/MP3/WMA/M4A/AAC file, or Silent. The ringtone rings **three times** when a focus
  session or break ends; **Silence** under the clock stops it early. Reminders ring once
  with their own sound.

- **Screen breaks** remind you to rest your eyes, every 1 to 240 minutes, and stay quiet during
  a focus break. Click the history button in the timer to open the full Focus window; they are
  at the bottom left.

## Quick add

Press **Ctrl + Alt + A**, or right-click the tray icon and choose **Quick add**.

- A day or a time makes a reminder, plain text makes a task, and `note:` in front makes a
  note. **Tab** or the chips change the kind; **Enter** saves; **Esc** closes.
- It understands lines like `tomorrow 5pm`, `friday at 9`, `in 20 minutes` and
  `every monday 9am`.
- Pick another shortcut, or none, in **Settings → General → Shortcuts**.

## Clipboard pill and typing

- Turn the pill on or off in **Settings → General**, or right-click it. It stays on top
  of every window, full-screen ones included.
- Click into the app you want to type in, then click the pill and **Type**. The pill never
  takes the keyboard, so your cursor stays where it was. **Esc** stops the typing.
- **Ctrl + Win** does the same as **Type** without opening the pill: put your cursor where the text
  should go, then press the keys and let go. Pick another shortcut, or none, in **Smart Clipboard →
  Settings**. It also works while the pill is turned off.
- **Trace** closes the pill and, one second later, lets you drag a box over the text to copy.
  Use that second to bring up what you want to read. The text then opens in the pill.
- **Smart Clipboard → Settings → Typing** has the speed, how many mistakes to make (or none),
  the rhythm and the pauses. **Try it** plays a sample with your settings. Every mistake is
  corrected, so the finished text always matches the original.

## Using the dock

- **Pins** — click **+** at the bottom to add apps or shortcuts. Right-click a pin to remove
  it, or click its pencil badge to change its icon (181 built-in icons, or your own SVGs in
  `%APPDATA%\RightDock\icons`).
- **Order** — drag an icon up or down, or right-click it and choose **Move up** or **Move down**.
- **Side and screen** — **Settings → General → Dock position**. If the chosen screen is
  unplugged, the dock waits on the main one.
- **Modules** — click an icon to open its compact view beside the dock; the expand button
  in its header opens the full window.
- **Auto-hide** — move the pointer to the dock's edge to bring the dock in. Fullscreen apps
  hide it, and it comes back when they leave fullscreen. Turn auto-hide off in
  **Settings → General**.
- **Minimize and quit** — the last two buttons at the bottom of the dock. Minimize keeps
  Right Dock running in the tray; quit closes it.
- **Tray icon** — left-click to bring the dock back. Right-click for **Open Right Dock**,
  **Quick add**, **Copy text from the screen**, **Minimize to tray**, **Restart Right Dock** and **Exit Right Dock**.
- **Settings** — the gear at the bottom of the dock: General (position, auto-hide,
  shortcuts, clipboard pill, focus message), Appearance (module colors, dock width and color,
  icon color and size), Modules, Notifications (notices and sounds), Data (automatic
  backup, restore, integrity check) and Startup.

## Your data

Everything stays in `%APPDATA%\RightDock` — no telemetry, no account, no network access.

| Path | Contents |
| --- | --- |
| `rightdock.db` | All module data (SQLite) |
| `settings.json` | Dock and timer settings, including module colors, dock width and color, icon size, clock font and color |
| `pins.json` | Pinned apps and their icons |
| `icons\` | Your own SVG icons |
| `backups\` | Automatic backups (unless you chose another folder) and safety copies made before a restore |
| `logs\` | App logs (no clipboard or note text is logged) |

**Back up every day** keeps the last 7 days. Choose a folder that OneDrive or Google Drive copies
to be safe if the disk fails. **Create backup…** saves the database, pins, settings and icons in one zip. **Restore** checks the
zip, keeps a safety copy of your current data, and restarts Right Dock to apply it.

> **Upgrading from 1.x:** Habits, Medication, Health & Lifestyle, Calendar, Statistics and
> Learning were removed in 2.0.0. Their data stays untouched in `rightdock.db`.

## Project layout

```
RightDock/
├─ App.xaml(.cs)            Start-up, single instance, restart after restore
├─ MainWindow.xaml(.cs)     The dock: pins, module buttons, auto-hide
├─ DragReorder.cs           Dragging dock icons into another order
├─ AppBarDock.cs            Reserves the screen edge with the Windows shell
├─ TrayIcon.cs              Notification-area icon and menu
├─ SettingsWindow.xaml(.cs) Settings
├─ AppSettings.cs           settings.json
├─ Data/                    SQLite database, stores, backup and restore
├─ Services/                Scheduler, notices, sound, typing, shortcuts, screen text and dock place
├─ Modules/                 Shared theme and the eight modules (Focus/ has the timer window)
├─ Resources/RightDock.ico  The green app icon
├─ installer/RightDock.iss  Inno Setup installer script
├─ tests/RightDock.Tests/   Automated checks
└─ tools/
   ├─ publish.ps1           Builds the portable zip and, optionally, the installer
   ├─ make-icon.ps1         Redraws Resources\RightDock.ico
   └─ gen-icons.js          Rebuilds the built-in icon catalog from lucide-icon-nodes.json
```

## Known limitations

- Sounds play on the Windows default output device.
- Alerts appear while Right Dock is running; there are no Windows notifications when it's
  closed.
- The clipboard pill and notices always appear on the main screen.
- Copying text from the screen uses the text reader of your Windows language. If Windows has
  none for it, Right Dock tells you where to add it.
- Passwords stay out of the history only when the app you copy from marks them as private;
  most password managers and browsers do.
- Smart Clipboard keeps text only (no images or files). It can't type into apps running as
  administrator unless Right Dock does too.
- Builds are 64-bit (win-x64) only.

## Third-party notices

Icons and libraries are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md): Lucide
(ISC), Feather (MIT), Microsoft.Data.Sqlite (MIT), SQLite (public domain) and the
Windows SDK files that Microsoft supplies for .NET. The built-in
ringtones are generated by the app; Windows sounds are read from your own Windows folder.

## License

No license file is included yet. Until one is added, the source is for viewing and personal
use only; third-party assets keep their own licenses.
