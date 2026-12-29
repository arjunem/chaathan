# Dashboard

A full-screen planner that Chaathan opens on demand. It has five tabs (Today, Week, Knowledge, Projects and Year)
made of widgets you can show, hide, resize and rearrange. The look is a choice of themes, with
Glass (frosted cards, with Shade and Colour sliders) as the default.

Drag a tab onto another to reorder them (Ctrl+Tab follows the new order). The Today hero greets you by name ("Good evening, Arjun."):
set the name in **Settings** › **Character**, or `Dashboard` > `ProfileName` in settings.json. The Today hero has a **Knowledge** button that opens the Knowledge tab and
shows how many of today's study sessions are done.

The hero has six designs, stepped through with **‹ ›** in its top-right corner: Classic, Quiet
(greeting and one summary line, the day as a bar along the bottom), Next up (the date beside your
next meeting or study session, with Join or Start), Day timeline (06:00 to 23:00 with meetings,
study sessions and a "now" mark), Stat row (day, water and study; water and study are clickable)
and Date in the ring. The choice is kept on this machine (WebView local storage), not in the journal.

Design mockup: the "Chaathan dashboard design" canvas (Claude artifact). It shows Today, Week,
Year, six other themes and the widget edit mode.

## Opening it

- The side tab on the right edge of the screen: click it. Right-click it for quick actions (see
  [the side tab](Phase1-App.md#side-tab)).
- The tray menu: **Open dashboard**, or **Settings...** to open it with Settings showing.
- Double-clicking the tray icon. ("Call Chaathan now" is in the tray menu, and is the face button in the
  dashboard's top bar: he walks in over the dashboard.)
- A global hotkey, **Ctrl+Alt+D** by default. It is `Dashboard.Hotkey` in `settings.json`.
- Your voice:
  - Say "dashboard" while one of Chaathan's bubbles is waiting for an answer.
  - Say "Chaathan dashboard" at any other time. This is off by default: turn on
    **Listen for "Chaathan dashboard"** in **Settings** › **Character**. Only while it is on, the microphone
    stays open, listening offline for those two words.
- **Esc** or **×** closes it.

## Settings

The gear in the top bar opens **Settings** (so does the tray's **Settings...**). Every setting is here, in five groups:

- **Reminders**: the water reminder and how often, pause, waiting during calls, the battery alert.
- **Character**: your name, which character, the side he comes from, where he stops, his size, sound,
  answering by voice, listening for "Chaathan dashboard", hiding from screen sharing, your characters folder.
- **Meetings**: the Google Calendar account, the reminder before meetings, the nudge, the Windows
  notification and the morning agenda.
- **Notion**: the sync status, Sync now, the token (read from the clipboard by the app, never by the page) and
  syncing automatically.
- **App**: the speech bubble colours, the vitals widget, the side tab, starting with Windows, the dashboard hotkey (shown;
  changed in settings.json), Bluetooth devices and the settings folder.

The page only asks: the app accepts only the listed choices and applies them itself. The tray menu is
short: **Open dashboard**, **Call Chaathan now**, **Settings...**, **Pause for 1 hour** and **Quit**. It
stays as the way back in, and Windows notifications come from it.

### Full screen or floating

- It opens full screen on the monitor under the pointer, or floating where it last floated.
- The float button, or a double-click on an empty part of the top bar, switches between the two.
- Dragging the top bar moves a floating window to any monitor, with Windows' own snapping.
  Dragging the bar of the full-screen dashboard pulls it out into a floating window.
  Snapping a floating window to a screen's top edge (or Win+Up) fills that screen.
- A floating window resizes from its edges. When the window is short, the page scrolls.
- **Next screen** (shown with two or more monitors) moves it to the next monitor, left to right.
  **Minimise** is there too.
- Whether it floats, and the floating bounds, are saved per PC in `settings.json`
  (`Dashboard.Window`). If that monitor is gone, it floats on the current one instead.

## Widgets

| Tab | Widget | Suggested sizes (columns × rows) |
| --- | --- | --- |
| Today | Today (date, greeting, day ring, next meeting) | 2×1, 2×2 |
| | Calendar (month) | 1×1, 2×1, 1×2, 2×2 |
| | Meetings (today, with Join) | 1×1, 2×1, 1×2, 2×2 |
| | Notes (checklist) | 1×2, 2×1, 2×2 |
| | Water (glasses vs goal, −/+) | 1×1, 2×1, 2×2 |
| | Sleep (bed and wake time, or hours typed in; week bars) | 1×1, 2×1, 2×2 |
| | Reading (books, pages, minutes) | 2×1, 2×2 |
| | Habits (the last 7 days per habit, streaks, days off) | 1×2, 2×1, 2×2 |
| Week | Week calendar (Google meetings, habits that have a time and, by the setting, learning sessions, project blocks and working hours) | 4×2, 3×2 |
| | The week in numbers | 4×1, 2×2 |
| Knowledge | Today's sessions (timeline with ✓) | 1×2, 2×2, 1×1 |
| | Focus course (one at a time, ±10 min, 7-day bars) | 1×2, 2×2 |
| | Courses (list, add a course) | 1×2, 2×2, 2×1 |
| | Calendar with lessons (dots per course, day agenda) | 1×2, 2×2 |
| | Progress tiles (ring and 7-day sparkline) | 2×1, 2×2, 4×1 |
| | Study streak (5-week heatmap) | 2×1, 2×2 |
| Projects | Projects (work and personal, filter, ▶ timer, hours vs weekly target) | 1×2, 2×2, 2×1 |
| | Timer and today (running timer, work / personal / learning today, the working day) | 2×1, 1×2, 2×2 |
| | Time this week (stacked bars per day; per-project targets in the large size) | 2×1, 2×2, 4×1 |
| | Working hours and calendar (hours, working days, what the Week calendar shows) | 2×1, 1×2, 2×2 |
| Year | Life areas (0–10 a week) | 2×2, 4×2 |
| | Balance (radar) | 2×2, 1×2 |
| | Year heatmap (goals met per day) | 4×1 |

The grid is 4 columns wide on a wide window and reflows as the window is resized: it keeps as
many columns as fit at about 260 px each (down to one), and a widget wider than the grid takes the
whole row. Widgets are placed in order, each in the first place it fits, so a small one can drop
into a gap earlier on. Then no hole is left that a neighbour can fill: the widget left of a gap
grows right into it (else the one above grows down, the one to its right grows left, the one below
grows up). A widget draws for the room it really has, and its insides follow the slot's size with
container queries: lists go into columns when wide, numbers and padding shrink when narrow. The
grid scrolls when the widgets need more rows.

**Edit widgets** turns on edit mode: widgets jiggle, **−** hides one, **+ name** in the top bar
brings it back, and dragging (or **‹ ›**) moves it. Drag the round handle at a widget's
bottom-right corner to resize it: the size snaps to whole cells, from the widget's smallest
suggested size up to 4 × 4, and the page reflows as you drag. The widget you resized last keeps its
size and only grows into a hole when no other neighbour can, so making it smaller gives the room to
the others. The size button steps through the suggested sizes in the table. Every widget stays on
its own tab.

Water counts itself: each **yes** to Chaathan's water reminder adds a glass, and the widget
has −/+ too. Sleep, reading, notes, habits and life areas are entered on the dashboard. Google
Calendar stays read-only: meetings are shown and can be joined, never moved or created.

## Architecture

```
src/Chaathan.Core/        Journal (the data), JournalStore, DashboardSnapshot (what a page
                          shows), DashboardCommands (what a page can change), WidgetLayout,
                          WeekStats, Hotkey parsing: no WPF, unit tested
src/Chaathan.Dashboard/   new WPF library: DashboardWindow hosting WebView2, the bridge
  web/                    index.html, app.css and app.js: the page itself, with no build step
src/Chaathan.App/         opens the window (tray, hotkey, voice), passes in meetings, counts water
```

- **WebView2** shows the page. It uses the Edge engine that ships with Windows 11 (on
  Windows 10 it comes with Edge), so the installer grows by about 2 MB.
- **On demand:** the WebView2 is created when the dashboard opens and destroyed when it
  closes. It costs about 100–200 MB of memory while open and nothing after it closes. It takes
  up to a second to open.
- **Locked down:**
  - The page is served from the app folder under the private host `https://chaathan.dashboard/`.
  - Any other navigation and new windows are blocked.
  - Messages are accepted only from that origin.
  - Dev tools and the browser's own menus are off.
  - Meeting links are opened by C#, only when they are https.
- **One source of truth:**
  - C# sends the page a JSON snapshot. The page sends back commands such as
    `{"type":"water.add","delta":1}`.
  - C# applies each command to the journal, saves it and sends a fresh snapshot.
  - The page holds no data of its own.

### Bridge messages

The page sends these to C#:

- `ready` and `close`.
- **Water and sleep:** `water.add {delta}` and `sleep.set {bed, wake}`, or `sleep.hours {hours}` to log the total directly (0 clears it; the last one used wins).
- **Reading:** `reading.add {minutes, pages, id?}` (pages go to the book `id`, or the current one),
  `book.page {id, page}` ("I'm on page N": the difference is logged as today's reading),
  `book.add` and `book.edit {id}` with `{title, author, currentPage, totalPages, finishBy}`,
  `book.pick {id}`, `book.finish {id}` and `book.delete {id}`.
  `goals.set` takes `readingBy` (`minutes` or `pages`), `reading` (minutes) and `readingPages`.
- **Notes:** `note.add {text}`, `note.toggle {id}` and `note.delete {id}`.
- **Habits:** `habit.add {name}`, `habit.toggle {id, date?}` (today, or one of the 6 days before), `habit.days {id, days}`
  (0 = Sunday; at least one), `habit.rename {id, name}` and `habit.delete {id}`. A habit's days off don't break its
  streak and leave it out of that day's score, the weekly "Habits done" and the Notion daily log.
- **Life areas:** `area.set {index, score}` and `area.rename {index, name}`.
- **Meetings and week:** `meeting.join {id}` and `week.show {offset}`, which reads that week's meetings.
- **Projects:** `project.add {name, kind}` (`work` or `personal`), `project.save {id, name?, kind?, color?, status?,
  weeklyHours?, deadline?, description?, workStart?, workEnd?}` (an empty `deadline` clears it, as do both times empty), `project.schedule {id, days?, time?, minutes?}`
  (`time: ""` takes the block off the calendar), `project.delete {id}` and `project.log {id, minutes, note?}`
  (−600 to 600; taking back only removes this PC's time today). `timer.start {id}` stops any running timer first;
  `timer.stop` logs whole minutes on the day it started. `note.add` takes an optional `projectId`, and
  `note.project {id, projectId}` links a note (an empty `projectId` unlinks it). `workhours.set {start?, end?, days?}`.
- **The Week calendar:** `calendar.shows {v}`, one of `meetings`, `learning`, `projects` or `all` (the radio buttons).
- **One day:** `day.show {date}` opens a day's details ("yyyy-MM-dd", at most a year from today) and
  reads the meetings of its week; an empty or missing date closes them. Clicking a date in the
  Calendar or a square in the Year heatmap sends it. The panel shows that day's water, sleep,
  reading (book by book), habits, notes added or ticked off, meetings and the share of goals met;
  ← and → step a day, Esc closes. It only shows: logging still happens on the Today cards.
- **Layout and look:** `layout.set {widgets}` and `look.set {theme, shade, hue}`.

C# sends the page one message, `snapshot` with the whole state. It sends it again after every
change and once a minute for the clock.

## Data, ready for sync between devices

The dashboard's data is in `%AppData%\Chaathan\journal.json`, separate from `settings.json`.
It is built so that two PCs can be merged later:

- Every item has a fixed id, `UpdatedAt` (UTC) and the `DeviceId` that changed it last.
- **Water and reading** are stored as one entry per change (`+1` glass, `+10` minutes), not as
  totals. A day's total is the sum, so entries from two PCs simply add up.
- **Sleep, habit ticks, life-area scores and goals** keep one value per item. The
  newest `UpdatedAt` wins.
- **Books** are a list merged by id, newest winning. The book shown is the one still being read
  with the latest `PickedAt`; picking a book always puts it ahead of the current one, even when
  another device's clock is ahead. Reading entries carry the `BookId` their pages were in.
- **Notes, habits and books** are never removed: deleting sets `Deleted` and keeps the item (a
  deleted book's title and author are cleared), so a merge can't bring it back.
- Version 2 journals kept a single `Book`, with no author. Loading one moves it to `Books` and
  splits "Deep Work by Cal Newport" into the title and the author.
- `Journal.Merge(other)` follows those rules and is unit tested. Nothing calls it yet: the
  transport (a OneDrive folder, Google Drive's hidden app folder or a backend) is a later choice.
- Everything goes through `IJournalStore` (`JournalStore` saves the JSON file), so the storage
  can change without touching the page.

These settings stay on each PC, in `settings.json` under `Dashboard`:

- the widget layout, the theme, Shade and Colour
- the hotkey and the voice switch
- `DeviceId`

## Files

| Where | What |
| --- | --- |
| `%AppData%\Chaathan\journal.json` | Water, sleep, reading, notes, habits, life areas, goals, courses, projects, time and working hours |
| `%AppData%\Chaathan\settings.json` | `Dashboard` (layout, look, hotkey, voice) and `DeviceId` |
| `%LocalAppData%\Chaathan\WebView2\` | The WebView2 cache: safe to delete |

## Not in this version

- Syncing between devices: the data is ready for it, the transport isn't built.
- Moving or creating Google Calendar events: the app has read-only access.
- The reference's "brain dump" box and AI sorting.

## Projects

Work and personal projects, the time spent on them and the working day, next to the learning time
from the Knowledge tab.

- A project is **Work** or **Personal**, has a colour, a status (Active, Paused, Done), an optional
  weekly-hours target, deadline and description. Click one to open its panel.
- **Daily working time**, in a project's *Edit*, gives it its own hours (09:00–18:00, 11:00–23:00); the end is
  after the start, on the same day. The panel shows them, and on working days today's time against them.
  Empty follows the usual working hours. The day bar keeps to the usual hours.
- **Time:** ▶ starts the timer (one at a time; starting another stops the first and logs it). The panel
  also logs time by hand (−15, +15, +30, +1h, or a note and Enter for 30 minutes). **+ Custom time**, on
  "Timer and today" and in the panel, logs any amount: a from–to range or hours and minutes, today or
  up to 30 days back, with a note (`project.log {id, date?, start?, end?, minutes?, note?}`). The running timer
  counts in today's and the week's totals straight away.
- **Notes:** a note added in a project's panel belongs to it, and an existing note can be added there.
  Those notes also show on the Today tab's Notes card, with the project's name as a tag that opens it.
  Notion sync leaves the link alone.
- **Learning** on this tab is the study time from the Knowledge tab. It shows in weeks that have some; the
  *Learning* switch on "Time this week" shows or hides it, there and on "Timer and today", until the page is reloaded.
- **Working hours** (09:00–17:30 on weekdays to start with) set the day bar on "Timer and today", the work
  target and the shaded bands on the Week calendar: on working days, one per active project in its colour and
  with its name, over its own daily working time or the usual hours (a personal project only with its own).
  "Working hours and calendar" draws the same bands as a small week when it has the room. Click one to open the project.
- **The Week calendar** is the main calendar. Its radio buttons (on the calendar itself, and on "Working
  hours and calendar") choose what it shows besides meetings and habits: **Meetings only**, **+ Learning**
  (each course's session, if its *Show in calendar* is on), **+ Projects** (each project's block, from
  its panel's *On the calendar*, and the working hours) or **Everything**, the default. It is
  `Dashboard.CalendarShows` in settings.json. Clicking a learning or project block opens it.
- The day panel shows the time per project and the learning time of that day.
- Projects, time, the timer and the working hours are kept in `journal.json` and merge like the rest:
  projects and time entries by id, the timer and the working hours newest winning. Projects sync with
  Notion and time is sent there: see [Notion sync](Notion.md#projects). The timer and the working hours
  stay on the PC.

## Knowledge

Learning courses, from the [Learning widgets spec](Learning-Widgets.md). A course has a lesson count,
modules, a colour and a daily schedule (days, time, minutes). Click a course anywhere to open its
panel: total time, streak, today, finish-by date, the **syllabus**, time by section, minutes per day
over 14 days, the schedule (changes save at once), the sessions logged from AI chats, and **Edit** for
everything else.

- The syllabus is a checklist under section headings. Tick a lesson done, **Skip** it (it leaves the
  total) or **Bring back** a skipped one; finished sections fold away. Add a lesson at the end of a section,
  or paste a whole plan with **+ Sections or lessons** (`# Section` lines, then lessons; `[x]` for done).
- With a syllabus, the progress, the next lesson and the sections come from the lessons.

- A session is done when ✓ is ticked or the day's minutes reach the goal.
- The Today calendar shows a dot per course on its days; the switch under the Knowledge calendar turns
  that off (`Dashboard.LearningInCalendar`).
- Chaathan walks in 10 minutes before each session of a course with **Chaathan reminds me** on, and
  peeks in 15 minutes after it started if it still isn't done. **Yes** ticks the session; **next time**
  comes back in 10 minutes. Pausing reminders pauses these too.
- Courses, minutes and ticks are kept in `journal.json`. Courses and sessions sync with Notion: see
  [Notion sync](Notion.md#learning-the-knowledge-tab) and the [prompt](Learning-Log-Prompt.md).
