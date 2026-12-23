# Chaathan Phase 1 app

A tray app (C# / .NET 10 / WPF). Chaathan walks along the top of the taskbar and reminds
you to drink water. It replaces the Phase 0 PowerShell + Task Scheduler prototype.

## Layout

```
Chaathan.slnx
src/Chaathan.Core/      reminder engine, settings (no WPF, fully testable)
src/Chaathan.App/       tray icon, companion window, character loading
  Characters/           *.Character.xaml files copied next to Chaathan.exe
  Assets/chaathan.ico   tray and app icon
tests/Chaathan.Tests/   xUnit tests for the engine and settings
```

## First run

1. In the repo folder:

   ```
   dotnet test
   dotnet run --project src/Chaathan.App
   ```

2. Chaathan says hello on the first start. After that, look for his face in the tray
   (near the clock; it may be under the ^ arrow). Double-click it to call him at any time.

## Installer

```
pwsh scripts/make-installer.ps1
```

This runs the tests and writes `releases\Chaathan-win-Setup.exe` (Velopack, x64, includes .NET).
It installs per user into `%LocalAppData%\Chaathan` with Desktop and Start menu shortcuts, so no
admin is needed. Uninstall from Windows Settings > Apps. Settings in `%AppData%\Chaathan` are kept.

Raise `<Version>` in `Chaathan.App.csproj` for each new release. The installer is not
code-signed, so Windows SmartScreen may warn: **More info**, then **Run anyway**.

## Tray menu (right-click)

The tray menu is short. It is the way in, and back in if the dashboard can't open; Windows
notifications come from it too.

- **Next: Water at 10:45** shows when he will come next (and the next meeting, if any).
- **Open dashboard** (also a double-click on the tray icon, or Ctrl+Alt+D).
- **Call Chaathan now** shows a preview. It doesn't change the schedule. The dashboard's top bar
  has the same button.
- **Settings...** opens the dashboard with its Settings panel showing.
- **Pause for 1 hour** / **Resume reminders**.
- **Quit**.

## Side tab

The everyday way in: a thin tab on the right edge of the main screen. With the pointer on it, it
slides out and shows his face.

- **Click** opens the dashboard.
- **Right-click** opens the quick actions: what is next and how many glasses so far, **Open
  dashboard**, **Call Chaathan now**, **Add a glass of water** (counted on the dashboard, like a
  "yes" to the water bubble), **Pause for 1 hour** / **Resume reminders**, **Settings...** and
  **Hide this tab**.
- **Drag** it up or down the edge; the place is kept (`SideTabPosition`, 0 top to 1 bottom). It
  follows the taskbar and screen changes.
- It hides while a full-screen app, game or presentation is in front, and during a call (any call
  app with the microphone, whether or not reminders wait for calls).
- Like his own window it is always on top, never takes focus, is not in Alt+Tab, and with **Hide
  me from screen sharing** on it is left out of screen sharing and recordings.
- On by default; **Settings** › **App** › **Side tab** turns it off or on (`ShowSideTab`). The tray
  stays, so you can always get back in.

## Settings (in the dashboard)

The gear in the dashboard's top bar opens Settings. Its groups:

- **Reminders**: **Water reminder** on or off; **Remind me every** 30, 45, 60 or 90 minutes;
  **Pause for 1 hour**; **Wait while I'm on a call** (on by default): while a call app (Teams, a
  browser for Google Meet, Zoom, Slack, Webex, Discord...) has an open microphone stream, reminders
  wait and come once it closes, one of each. Meeting reminders come as a Windows notification
  instead. It asks Windows' audio mixer which apps are recording; it never hears what is said.
  **Call Chaathan now** still comes during a call. **Battery alert** for Bluetooth devices.
- **Character**: your name; **Character** switches character; **Comes from** picks the left or right
  edge; **Stops at** sets how far in he comes: 10, 15 or 20%; **Size** draws him Small, Medium or
  Large, from the next appearance; **Sound**; **Answer by voice** (see "Answering by voice" below);
  **Listen for "Chaathan dashboard"**; **Hide me from screen sharing** (on by default) leaves the
  companion window out of screen sharing, screenshots and recordings. You still see him. Turn it
  off to record him. **My characters** opens the folder where you drop your own.
- **Meetings**: your Google Calendar meetings, signing in and out, and how you are reminded (see below).
- **Notion**: the sync (see [Notion.md](Notion.md)).
- **App**: **Speech bubbles** draws the speech bubble and the vitals widget Light or Dark; **Vitals
  widget** shows or hides it (see below); **Side tab** shows or hides the tab on the screen's edge
  (see below); **Start with Windows** uses the per-user Run key, so no
  admin is needed; the dashboard hotkey; **Bluetooth devices**; **Settings folder** opens
  `%AppData%\Chaathan` (`settings.json`, `log.txt`).

## How an appearance works

1. The window (330 high, transparent, always on top, never steals focus, hidden from Alt+Tab)
   sits on top of the taskbar of the screen the mouse pointer is on. It reaches from the chosen
   edge to where he stops and never past the screen, so nothing shows on a neighbouring monitor.
2. He arrives according to the pose: walk (easing to a stop) or run in from the chosen edge (`ComeFrom`) and stop
   `StopPercent` (10-20) of the screen width from it, peek round that edge, or fade in for
   meditate and rest. On narrow screens he stops a little further in so the bubble fits.
3. A speech bubble shows the message, and his mouth flaps for about 2.4 seconds. Then he
   shows the mood face and blinks every few seconds.
4. **Yes, I will** (or a click on him) makes him laugh, hop twice and dash off in a "Shazam!"
   flash. **Remind me next time** makes him sad: his head droops and he walks away slowly. He
   does the same if nobody answers in 60 seconds (`StaySeconds`). An unanswered greeting just
   leaves the way he came. Either way he comes again at the next regular slot.
5. If several reminders are due, they wait in a queue and come one at a time.

## Schedule rules (ReminderEngine)

- The default is every 45 min, 9:00 to 18:00, Monday to Friday. The first reminder of the
  day is at 9:45. All of this can be edited in `settings.json`.
- If the PC was asleep through several slots, he comes once, not once per slot. He won't
  come for a missed slot after hours.
- After a pause ends, an overdue reminder comes once.

## Vitals widget

A small always-on-top speech bubble from the character's head, bottom right until you drag it
elsewhere. It shows:

- CPU and RAM in use, with their peaks.
- How many processes and threads are running, with their peaks.
- The top three apps by RAM, CPU or threads (the **by ...** button switches). Processes with the
  same name are added together; `chrome ×23` is 23 of them. RAM is the private working set, as in
  Task Manager.
- Chaathan's own RAM and threads.

His face is happy while all is calm, surprised from 60% CPU or 75% RAM, and sad from 85% CPU or
90% RAM. **–** (or a click on him) shrinks it to one line of CPU and RAM; **×** hides it.
Right-click it to reset the peaks. Peaks start again each time the widget is opened. It reads
the system every 2 seconds, and only while it is showing.

## Meetings (Google Calendar)

The README describes the one-time setup. After you sign in:

- Every 5 minutes, and after the PC wakes, it reads today's and tomorrow's events from your
  primary calendar. If that fails it keeps the last list and tries again, waiting longer each
  time (up to 30 minutes). Add more calendar ids to `Meetings.CalendarIds` in `settings.json`
  to read those too.
- **Remind me** (1, 5, 10 or 15 minutes before; 5 by default): Chaathan walks in with the title
  and **Join** (when the event has a Meet, Zoom, Teams or Webex link), **OK** and **Snooze 2 min**.
  Join opens only `https://` links.
- **Nudge again when it starts**: if you didn't answer, he runs in again at the start time. Join
  or OK means no nudge.
- **Windows notification**: a notification with each reminder. It also comes while Chaathan is
  paused, when he doesn't walk in.
- **Morning agenda**: once a day, from 08:30 (`Meetings.AgendaAfter`), he peeks in with what's
  left today. He stays quiet on a weekend with no meetings.
- He leaves out all-day events, cancelled ones, ones you declined, and ones marked "free".
- **Settings > Meetings > Show meetings** lists today and tomorrow, with the current meeting
  highlighted, and has **Sign in**, **Sign out** and **Refresh**.

The access is `calendar.readonly` only. The token is encrypted with Windows DPAPI in
`%LocalAppData%\Chaathan\Google` and works only for your Windows account on this PC. If Google
stops accepting it (expired or removed), Chaathan sends one notification and waits for you to
sign in again. It never opens a browser on its own. `log.txt` gets counts and errors, never
meeting titles.

## Characters

The app ships with **Chaathan Fluid** (the default) and **Chaathan_original**; the installer includes exactly the files in
`src/Chaathan.App/Characters/`. Any `<Name>.Character.xaml` in `Characters\` next to the exe, or in `%AppData%\Chaathan\Characters\`,
shows up in **Settings > Character**. The root must be a sized `Canvas` with the feet on its bottom edge.
Named parts are optional. Names ignore case, `-` and `_`.

| Purpose | Names (aliases from svg2xaml.py in brackets) |
| --- | --- |
| Standing body, swapped for poses | `PoseStand` (`PoseStanding`) |
| Poses | `PoseRun`, `PoseMeditate`, `PosePeek`, `PoseRest` |
| Eyes | `Eyes`, `EyesBlink` (`EyesClosed`), `EyesHappy`, `EyesSleepy` |
| Mouths | `MouthHappy` (`Mouth`), `MouthSurprised`, `MouthSmirk`, `MouthClosed`, `MouthOpenSmall`, `MouthLaugh`, `MouthThinking`, `MouthSad` |
| Swing while walking | `LegLeft` (`LegL`), `LegRight` (`LegR`), `ArmLeft` (`ArmL`), `ArmRight` (`ArmR`), `Tail`, `Head` |
| Jointed walk | `KneeLeft`, `KneeRight` (inside the legs), `AnkleLeft`, `AnkleRight` (inside the knees), `ElbowLeft`, `ElbowRight` (inside the arms), `UpperBody`, `UpperBack` (everything above the legs); joints need a `RotateTransform` |

A character with knees is posed frame by frame (`FluidWalker.cs`): its steps follow the ground
covered, so the feet don't slide. Draw it facing right and centred in its canvas.

A swinging part uses its own `RotateTransform` (its `CenterX`/`CenterY` is the pivot) if it has
one. `Tag="0.35"` scales the swing.

## Answering by voice

Once he has finished talking, the bubble shows a small 🎤 hint and you can answer out loud:

| Say | Same as |
| --- | --- |
| yes, yeah, yep, yes I will, okay, ok, done, accept, sure, will do, sheri, sheri da, athe, kudichu, kudikkam, ippo kudikkam | **Yes, I will** / **OK** |
| no, nope, skip, next time, remind me next time, later, not now, snooze, venda, illa, pinne, pinne mathi, pinne varu, adutha thavana, ippo venda, ippo illa | **Remind me next time** / **Snooze 2 min** |
| join, join meeting, join the meeting, join cheyyam, join cheyyu | **Join** (only when the meeting has a link) |

Windows has no Malayalam recognizer, so the Malayalam words are spelt the way they sound and
heard by the English one, which guesses their pronunciation from the spelling. Short, distinct
words work best; if one is often missed, try another spelling of it.

A character's own `yesButton` and `skipButton` labels can be said too, and so can its
`yesWords` and `skipWords` (see below), in any language spelt that way. They add to the
standard words and never change what one of those means. The standard words are in
`VoiceCommands.cs`.

It uses the Windows desktop speech recognizer (`System.Speech`) with only these phrases, so it
works offline and nothing is recorded or sent anywhere. The microphone is open only while the
bubble waits for an answer. If Windows has no recognizer or there is no microphone, it quietly
does nothing and says why in `log.txt`. If it never hears you, check that
**Settings > Privacy & security > Microphone > Let desktop apps access your microphone** is on.

## A character's own words

Put `<Name>.Voice.json` beside `<Name>.Character.xaml`. Every entry is optional:

```json
{
  "ask": "Time for water?",
  "yesButton": "Done",
  "yesReply": "Yay!",
  "skipButton": "Later",
  "skipReply": "Hmph!",
  "skipStyle": "Angry",
  "yesWords": ["kudichu", "sheri chechi"],
  "skipWords": ["pinne nokkam", "ippo patilla"]
}
```

`skipStyle` is `Sad` (default) or `Angry`; an angry character uses the `EyesAngry` and
`MouthAngry` parts if it has them.

## Sound

Built-in effects (made in code, `Sounds.cs`) play when the question appears, on "yes", with the
Shazam flash, and on "skip" (sad or huffy, following `skipStyle`).

A character can use recordings instead. Put them beside its `.Character.xaml`, as `.mp3`, `.wav`,
`.m4a` or `.wma`:

| File | Plays instead of the effect |
| --- | --- |
| `<Name>.Ask.mp3` | when it asks about water (not for greetings) |
| `<Name>.Yes.mp3` | on "yes" |
| `<Name>.Shazam.mp3` | with the flash |
| `<Name>.Skip.mp3` | on "skip", or when nobody answers |

Its mouth keeps moving while the question plays, and it waits (up to 8 seconds) for a reply to
finish before leaving. A new recording is used the next time that moment comes.

## Not in this version yet

- Microsoft 365 / Outlook calendar (the code reads meetings through `ICalendarSource`, so it can
  be added next to Google)
- Auto-update (needs a place to host releases)
- Thulli the water droplet character
- Settings window (edit hours and days without touching settings.json)
- Hiding during full-screen apps
