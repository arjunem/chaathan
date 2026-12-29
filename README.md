<p align="center"><img src="docs/media/logo.png" alt="Chaathan" width="128"></p>

# Chaathan

A personal desktop companion and day planner for Windows. Chaathan lives in your tray and on the
edge of your screen, and a full-screen dashboard keeps your day in one place: water, sleep, reading,
habits, notes, meetings, study, projects and time. He still walks along the taskbar when there is
something to tell you, but he is no longer just a reminder app.

<p align="center"><img src="docs/media/mascot.png" alt="Chaathan waving" width="240"></p>

![Chaathan asking you to drink water](docs/media/chaathan.png)

## Demo

| Say yes: a laugh, two hops and "SHAZAM!" | Say "next time": a sad walk home |
| --- | --- |
| ![Chaathan walks in, is told yes, and dashes off](docs/media/demo.gif) | ![Chaathan walks in, is skipped, and trudges away](docs/media/skip.gif) |

## Features

### The dashboard

A full-screen (or floating) planner with five tabs, made of widgets you can show, hide, resize
and rearrange. Open it from the side tab, the tray, **Ctrl+Alt+D**, or by voice. See
[the dashboard](docs/Dashboard.md).

- **Today**: a greeting with your name and six hero designs, a month calendar, today's meetings
  with **Join**, a notes checklist, water, sleep, reading and habits with streaks and days off.
- **Week**: a week calendar (Google meetings, timed habits, study sessions, project blocks and
  working hours) and the week in numbers.
- **Knowledge**: learning courses with a syllabus checklist, a daily schedule, minutes, streaks,
  a study heatmap and a reminder 10 minutes before each session. See
  [the learning widgets](docs/Learning-Widgets.md).
- **Projects**: work and personal projects with a start/stop timer, hours against a weekly target,
  time per day, and working hours that feed the calendar.
- **Year**: life-area scores with a radar and a year heatmap of goals met.
- Seven themes, including a glass theme with shade and colour sliders; drag tabs to reorder them;
  a daily summary from the calendar or the heatmap.

### The companion

- Walks, turns, hops and sulks along the top of your taskbar, with sound effects and his own voice.
- Asks about water every 45 minutes, 9:00 to 18:00 on weekdays (interval in **Settings**); each
  "yes" adds a glass on the dashboard.
- **Voice**: answer out loud ("yes", "skip", "join", "dashboard") with Windows' offline speech
  recognizer, which listens only while a bubble waits. Optionally listen for **"Chaathan
  dashboard"** at any time (off by default).
- Stays out of your calls: waits while Teams, Meet, Zoom or another call app has the microphone,
  and is hidden from screen sharing and recordings.
- Small, medium and large sizes, from the left or right edge; light and dark themes; your own
  characters, each with its own words and recorded voice.

### Everyday tools

- **Side tab**: a thin tab on the screen edge. Click it to open the dashboard; right-click for quick
  actions (add a glass of water, call Chaathan, pause, settings). It hides during full-screen apps
  and calls.
- **Meetings**: reads your Google Calendar (read-only), walks in before each meeting with **Join**,
  nudges you as it starts, sends a Windows notification and gives a morning agenda.
  See [Meetings](#meetings).
- **Notion sync**: notes, books, courses and projects sync both ways with a Chaathan page in
  Notion; the daily log and project time log are pushed, and learning sessions from your AI chats
  are read. See [Notion sync](docs/Notion.md).
- **On your phone:** a small web page to log project time, tick lessons and add notes away from the PC, through
  Notion. See [Chaathan on the go](docs/Mobile.md).
- **Learning chats**: in a chat in Claude or ChatGPT, say **"Chaathan, save the plan"** to put a
  syllabus in Notion and **"Chaathan, log it"** after each session. See
  [the prompts](docs/Learning-Log-Prompt.md).
- **Vitals widget**: CPU, RAM, process and thread counts with peaks, and the top apps.
- **Bluetooth**: connected devices with battery level, and an alert when a battery drops below a
  limit you pick.
- **Settings** in the dashboard: reminders, character, meetings, Notion and app options in one place.
- Lives in the tray, never steals keyboard focus (only the dashboard takes focus), can pause for an
  hour and start with Windows.

## Install

You need 64-bit Windows and, to build it, the [.NET 10 SDK](https://dotnet.microsoft.com/download)
and PowerShell 7.

```
git clone https://github.com/arjunem/chaathan.git
cd chaathan
pwsh scripts/make-installer.ps1
```

Run `releases\Chaathan-win-Setup.exe`. It installs for the current user. The app uses the shared
.NET 10 Desktop Runtime rather than carrying its own copy (about 5 MB installed instead of ~137 MB):
on a PC without it, Setup downloads and installs it first, which may ask for admin rights once. The installer is not
code-signed: if Windows SmartScreen warns, choose **More info**, then **Run anyway**.

To try it without installing:

```
dotnet run --project src/Chaathan.App
```

## Using it

Chaathan's face (the red and gold circle) sits in the tray, near the clock (it may be under the ^ arrow). Double-click it
to open the dashboard (Esc closes it). Right-click it for a short menu: **Open dashboard**, **Call
Chaathan now**, **Settings...**, **Pause for 1 hour** and **Quit**. Every setting is in the dashboard's
**Settings** (the gear in its top bar), which also has a **Call Chaathan now** button beside it.

The dashboard keeps your logs in `%AppData%\Chaathan\journal.json`. It needs the Microsoft Edge
WebView2 Runtime, which Windows 10 and 11 already have.

## Meetings

Chaathan can read your Google Calendar and remind you before meetings. It asks only for
**read-only calendar access** (`calendar.readonly`): it can't see your mail or change anything,
and it talks only to Google.

Google needs an OAuth client of your own first. You only do this once:

1. In the [Google Cloud console](https://console.cloud.google.com/), create a project, then
   enable the **Google Calendar API** under **APIs & Services > Library**.
2. Under **OAuth consent screen**, choose **External** and add the scope
   `.../auth/calendar.readonly`. Then **Publish app**, to move it to **In production**. In
   "Testing", Google ends the sign-in after 7 days.
3. Under **Credentials**, choose **Create credentials > OAuth client ID > Desktop app**, then
   download the JSON file.
4. Save it as `%AppData%\Chaathan\google-client.json`. Keep it out of git.
5. In the dashboard, open **Settings > Meetings > Sign in to Google** and allow access in the browser.
   The app isn't verified by Google, so Google warns "Google hasn't verified this app". It is
   your own app: choose **Advanced**, then **Go to ... (unsafe)**.

The sign-in is stored encrypted for your Windows account in `%LocalAppData%\Chaathan\Google`.
**Sign out** in the Meetings window deletes it and tells Google to remove the access. You can
also remove it at [myaccount.google.com/connections](https://myaccount.google.com/connections).

## Your own characters

Drop a `<Name>.Character.xaml` file into `%AppData%\Chaathan\Characters`, then pick it from the
**Character** menu. A `<Name>.Voice.json` file gives it its own words, and audio files such as
`<Name>.Ask.m4a` give it its own voice.

The [app guide](docs/Phase1-App.md) describes the character parts, voice files, recordings and
schedule rules.

## Project layout

| Folder | Contents |
| --- | --- |
| `src/Chaathan.App` | Tray icon, side tab, companion window, animation, sound, characters |
| `src/Chaathan.Core` | Reminder schedule, settings, sound effects, dashboard journal and widgets, Notion sync |
| `src/Chaathan.Dashboard` | Dashboard window (WebView2) and its page in `web/` |
| `tests/Chaathan.Tests` | Tests (`dotnet test`) |
| `scripts` | Installer build |
