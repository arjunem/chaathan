# Chaathan

A little desktop companion for Windows. Chaathan walks along the top of your taskbar and asks
whether you have had some water.

![Chaathan asking you to drink water](docs/media/chaathan.png)

## Demo

| Say yes: a laugh, two hops and "SHAZAM!" | Say "next time": a sad walk home |
| --- | --- |
| ![Chaathan walks in, is told yes, and dashes off](docs/media/demo.gif) | ![Chaathan walks in, is skipped, and trudges away](docs/media/skip.gif) |

## Features

- Reminds you every 45 minutes, 9:00 to 18:00 on weekdays. The interval is in the dashboard's **Settings**;
  the hours and days are in `settings.json`.
- A jointed character who walks, turns, hops and sulks.
- Sound effects, with a switch to turn them off.
- Answer out loud: say "yes" (or "okay", "accept", "sheri", "kudichu") and "skip" (or
  "next time", "later", "venda", "pinne"), or "join" for a meeting. A character can add its own
  words in any language. It uses Windows' own offline speech recognizer, listens only
  while the bubble is waiting for you, and can be turned off with **Answer by voice**.
- A full-screen dashboard with Today, Week, Knowledge and Year tabs: a month calendar and today's meetings,
  water (each "yes" to the water reminder adds a glass), sleep, reading, a notes checklist,
  habits with streaks, a week calendar with the week in numbers, life-area scores with a radar,
  and a year heatmap of goals met. Widgets can be hidden, resized and rearranged, and it has
  seven themes, including a glass theme with shade and colour sliders. Open it by
  clicking the tab on the right edge of the screen, double-clicking the tray icon, from the tray menu, with **Ctrl+Alt+D**, or by saying
  "dashboard" while a bubble waits. See [the dashboard](docs/Dashboard.md).
- **Knowledge**: learning courses with a syllabus checklist (sections and lessons you tick or skip),
  a daily schedule, minutes, streaks, a study heatmap and a reminder 10 minutes before each session.
  In a learning chat in Claude or ChatGPT, say **"Chaathan, save the plan"** to put the syllabus in
  Notion, and **"Chaathan, log it"** after each session. See [the prompts](docs/Learning-Log-Prompt.md).
- **Listen for "Chaathan dashboard"** (off by default) opens the dashboard by voice at any time.
  While it is on, the microphone stays open, listening only for that phrase.
- Stays out of your calls. While Teams, Google Meet (in a browser), Zoom or another call app has
  the microphone, he waits and comes once the call is over; a meeting reminder comes as a Windows
  notification instead. He is also left out of screen sharing, screenshots and recordings, so
  the people on a call never see him. Both are in **Settings**: **Wait while I'm on a call** and
  **Hide me from screen sharing** (turn that off to record him).
- Small, medium and large sizes, from the left or right edge of the screen.
- Light and dark themes.
- Add your own characters, each with its own words and recorded voice.
- Pause for an hour, or start with Windows.
- A small vitals widget: CPU, RAM, process and thread counts with their peaks, and the top apps.
- Lists connected Bluetooth devices with their battery level, and can notify you when a battery
  drops below a limit you pick (**Battery alert** in Settings).
- Reads your Google Calendar (read-only): lists today's and tomorrow's meetings, walks in a few
  minutes before each one with a **Join** button, nudges you again as it starts, sends a Windows
  notification, and tells you the day's meetings each morning. See [Meetings](#meetings).
- Lives in the tray and never steals keyboard focus from your work (only the dashboard takes
  focus, when you open it).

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

Chaathan's face sits in the tray, near the clock (it may be under the ^ arrow). Double-click it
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
| `src/Chaathan.App` | Tray icon, companion window, animation, sound, characters |
| `src/Chaathan.Core` | Reminder schedule, settings, sound effects, dashboard journal and widgets |
| `src/Chaathan.Dashboard` | Dashboard window (WebView2) and its page in `web/` |
| `tests/Chaathan.Tests` | Tests (`dotnet test`) |
| `scripts` | Installer build |
