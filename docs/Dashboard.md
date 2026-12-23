# Dashboard

A full-screen planner that Chaathan opens on demand. It has four tabs (Today, Week, Knowledge and Year)
made of widgets you can show, hide, resize and rearrange. The look is a choice of themes, with
Glass (frosted cards, with Shade and Colour sliders) as the default.

Drag a tab onto another to reorder them (Ctrl+Tab follows the new order). The Today hero greets you by name ("Good evening, Arjun."):
set the name from the tray menu's **Your name...**, or `Dashboard` > `ProfileName` in settings.json. The Today hero has a **Knowledge** button that opens the Knowledge tab and
shows how many of today's study sessions are done.

The hero has six designs, stepped through with **‹ ›** in its top-right corner: Classic, Quiet
(greeting and one summary line, the day as a bar along the bottom), Next up (the date beside your
next meeting or study session, with Join or Start), Day timeline (06:00 to 23:00 with meetings,
study sessions and a "now" mark), Stat row (day, water and study; water and study are clickable)
and Date in the ring. The choice is kept on this machine (WebView local storage), not in the journal.

Design mockup: the "Chaathan dashboard design" canvas (Claude artifact). It shows Today, Week,
Year, six other themes and the widget edit mode.

## Opening it

- The tray menu: **Dashboard...**
- Double-clicking the tray icon. ("Call Chaathan now" stays in the tray menu.)
- A global hotkey, **Ctrl+Alt+D** by default. It is `Dashboard.Hotkey` in `settings.json`.
- Your voice:
  - Say "dashboard" while one of Chaathan's bubbles is waiting for an answer.
  - Say "Chaathan dashboard" at any other time. This is off by default: turn on
    **Listen for "Chaathan dashboard"** in the tray menu. Only while it is on, the microphone
    stays open, listening offline for those two words.
- **Esc** or **×** closes it.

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

| Tab | Widget | Sizes (columns × rows) |
| --- | --- | --- |
| Today | Today (date, greeting, day ring, next meeting) | 2×1, 2×2 |
| | Calendar (month) | 1×1, 2×1, 1×2, 2×2 |
| | Meetings (today, with Join) | 1×1, 2×1, 1×2, 2×2 |
| | Notes (checklist) | 1×2, 2×1, 2×2 |
| | Water (glasses vs goal, −/+) | 1×1, 2×1, 2×2 |
| | Sleep (bed and wake time, or hours typed in; week bars) | 1×1, 2×1, 2×2 |
| | Reading (books, pages, minutes) | 2×1, 2×2 |
| | Habits (the last 7 days per habit, streaks, days off) | 1×2, 2×1, 2×2 |
| Week | Week calendar (Google meetings and habits that have a time) | 4×2, 3×2 |
| | The week in numbers | 4×1, 2×2 |
| Knowledge | Today's sessions (timeline with ✓) | 1×2, 2×2, 1×1 |
| | Focus course (one at a time, ±10 min, 7-day bars) | 1×2, 2×2 |
| | Courses (list, add a course) | 1×2, 2×2, 2×1 |
| | Calendar with lessons (dots per course, day agenda) | 1×2, 2×2 |
| | Progress tiles (ring and 7-day sparkline) | 2×1, 2×2, 4×1 |
| | Study streak (5-week heatmap) | 2×1, 2×2 |
| Year | Life areas (0–10 a week) | 2×2, 4×2 |
| | Balance (radar) | 2×2, 1×2 |
| | Year heatmap (goals met per day) | 4×1 |

The grid is 4 columns wide on a wide window and reflows as the window is resized: it keeps as
many columns as fit at about 260 px each (down to one), a widget wider than the grid takes the
whole row, and the widgets that no longer fit across wrap onto rows below. The grid scrolls when
the widgets need more rows. **Edit widgets**
turns on edit mode: widgets jiggle, **−** hides one, **+ name** in the top bar brings it back,
the size button cycles through the sizes and dragging (or **‹ ›**) moves it. Every widget
stays on its own tab.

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
| `%AppData%\Chaathan\journal.json` | Water, sleep, reading, notes, habits, life areas, goals |
| `%AppData%\Chaathan\settings.json` | `Dashboard` (layout, look, hotkey, voice) and `DeviceId` |
| `%LocalAppData%\Chaathan\WebView2\` | The WebView2 cache: safe to delete |

## Not in this version

- Syncing between devices: the data is ready for it, the transport isn't built.
- Moving or creating Google Calendar events: the app has read-only access.
- The reference's "brain dump" box and AI sorting.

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
