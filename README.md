# Chaathan

A little desktop companion for Windows. Chaathan walks along the top of your taskbar and asks
whether you have had some water.

![Chaathan asking you to drink water](docs/media/chaathan.png)

## Demo

| Say yes: a laugh, two hops and "SHAZAM!" | Say "next time": a sad walk home |
| --- | --- |
| ![Chaathan walks in, is told yes, and dashes off](docs/media/demo.gif) | ![Chaathan walks in, is skipped, and trudges away](docs/media/skip.gif) |

## Features

- Reminds you every 45 minutes, 9:00 to 18:00 on weekdays. The interval is in the tray menu;
  the hours and days are in `settings.json`.
- A jointed character who walks, turns, hops and sulks.
- Sound effects, with a switch to turn them off.
- Small, medium and large sizes, from the left or right edge of the screen.
- Light and dark themes.
- Add your own characters, each with its own words and recorded voice.
- Pause for an hour, or start with Windows.
- A small vitals widget: CPU, RAM, process and thread counts with their peaks, and the top apps.
- Lists connected Bluetooth devices with their battery level, and can notify you when a battery
  drops below a limit you pick (**Battery alert** in the tray menu).
- Lives in the tray and never steals keyboard focus from your work.

## Install

You need 64-bit Windows and, to build it, the [.NET 10 SDK](https://dotnet.microsoft.com/download)
and PowerShell 7.

```
git clone https://github.com/arjunem/chaathan.git
cd chaathan
pwsh scripts/make-installer.ps1
```

Run `releases\Chaathan-win-Setup.exe`. It installs for the current user, needs no admin rights,
and includes .NET, so it also runs on a PC that doesn't have it. The installer is not
code-signed: if Windows SmartScreen warns, choose **More info**, then **Run anyway**.

To try it without installing:

```
dotnet run --project src/Chaathan.App
```

## Using it

Chaathan's face sits in the tray, near the clock (it may be under the ^ arrow). Double-click it
to call him now. Right-click it for the options.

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
| `src/Chaathan.Core` | Reminder schedule, settings, sound effects |
| `tests/Chaathan.Tests` | Tests (`dotnet test`) |
| `scripts` | Installer build |
