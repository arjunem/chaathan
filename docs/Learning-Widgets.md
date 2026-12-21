# Learning course widgets – feature spec

Status: design approved by the owner on 2026-12-21. All 6 widget designs are kept.
Design reference: "Learning course widgets" design canvas, https://claude.ai/artifact/V81Hem5E7AGW4AUKyg9jTV (interactive; click any course).
Suggested repo path: `docs/Learning-Widgets.md`, with screens in `docs/learning-widgets/`.

> **As built:** the widgets are on the dashboard's **Knowledge** tab, drawn in HTML/SVG (the dashboard
> is a WebView2 page, not WPF). Courses, study minutes and ticks are kept in `journal.json` (so they merge
> and sync with the rest), not a separate `learning.json`. Notion sync and the "Chaathan, log it" prompt:
> [Notion.md](Notion.md#learning-the-knowledge-tab), [Learning-Log-Prompt.md](Learning-Log-Prompt.md).

## Screens

Overview of all six widgets:

![Overview](learning-widgets/00-overview.png)

| Widget | Screen |
|---|---|
| 01 Course list | ![01](learning-widgets/01-course-list.png) |
| 02 Focus card | ![02](learning-widgets/02-focus-card.png) |
| 03 Today's sessions | ![03](learning-widgets/03-todays-sessions.png) |
| 04 Progress tiles | ![04](learning-widgets/04-progress-tiles.png) |
| 05 Study streak | ![05](learning-widgets/05-study-streak.png) |
| 06 Calendar with lessons | ![06](learning-widgets/06-calendar-with-lessons.png) |

Detail panel (opens when a course is clicked):

![Detail panel](learning-widgets/07-detail-panel.png)

`learning-widgets/design-reference.dc.html` is the source of the design canvas. It is an HTML template, not app code, but it has the exact sizes, colours, spacing and chart maths (see its `renderVals()` script). Read it for any measurement this spec leaves out.

## 1. Goal

Add learning courses to Chaathan's Planner dashboard. A user tracks several courses. Each course has a progress count, a daily schedule (days of the week, a time and a duration), logged study minutes and modules. Courses show up in six dashboard widgets. They also show in the dashboard calendar, and Chaathan can remind the user before each session. Clicking a course anywhere opens a detail panel with charts and the schedule editor.

## 2. Look and feel (Ember theme)

Match the existing planner cards (Notes, Habits, Book widget).

| Token | Value | Use |
|---|---|---|
| Page background | `#110B08` | window |
| Card | `#1C1411`, 1px border `#2F231D`, radius 18 | widget card |
| Inner row or tile | `#221813`, radius 10–14, hover `#261B16` | rows, tiles, chart panels |
| Track | `#33261F` | empty progress bars and rings |
| Text | `#F4EBE4` | primary |
| Muted text | `#B3A196` | secondary |
| Label text | `#9D8A7F` | small labels (keep at least 4.5:1 on card) |
| Section label | `#C9B8AD`, 12px, semibold, letter-spacing 0.12em, UPPERCASE | card headers |
| Accent | `#FF7A2F` (primary buttons, today), `#FF8A3D` (headline numbers) | |
| Text on accent | `#1A0F0A` | |

Fonts: Outfit for numbers and headings (600–800), Inter for body text. In WPF, bundle the fonts or fall back to Segoe UI Variable.

Each course has its own colour, which the user picks. Default palette, in this order: `#FF8A3D` orange, `#F5C04A` amber, `#4FC3B5` teal, `#FF6B9A` pink, `#B48CFF` violet. A course's "tint" is its colour at about 15% alpha (hex + `26`).

Hit targets are at least 44×44 px. Icon-only buttons need an accessible name (`AutomationProperties.Name` in WPF).

## 3. Data model (Chaathan.Core)

```csharp
public sealed record Course(
    Guid Id,
    string Title,            // "MongoDB for Developers"
    string ShortName,        // "MongoDB" – used in tight widgets
    string Monogram,         // 2 chars, "Mo"; default = first 2 letters of ShortName
    string Color,            // "#FF8A3D"
    int LessonsDone,
    int LessonsTotal,
    string? NextLesson,      // "Aggregation pipeline"
    CourseSchedule Schedule,
    bool ShowInCalendar,     // default true
    bool RemindBefore,       // default true; Chaathan appears 10 min before
    IReadOnlyList<CourseModule> Modules,
    DateOnly? TargetDate);   // optional; otherwise ETA is computed

public sealed record CourseSchedule(
    DaysOfWeekMask Days,     // Mon..Sun flags
    TimeOnly Time,           // 07:00
    int DurationMinutes);    // daily goal, e.g. 30

public sealed record CourseModule(string Name, int LessonsTotal, int LessonsDone);

public sealed record StudyLog(Guid CourseId, DateOnly Date, int Minutes, Guid? ModuleId);

public sealed record SessionCheck(Guid CourseId, DateOnly Date, bool Done);
```

Notes:
- Store courses, logs and checks in `%AppData%\Chaathan\learning.json`, using the same atomic save as `SettingsStore`.
- "Minutes today" = sum of today's `StudyLog` rows for the course. The ±10 min buttons add or remove a log row, never below 0.
- Time by module = sum of `StudyLog.Minutes` grouped by module. Logs without a module go to "Other".
- A session is **done** when it has been ticked, or when today's minutes ≥ `DurationMinutes`.

### Derived values

| Value | Rule |
|---|---|
| Progress % | `round(LessonsDone / LessonsTotal * 100)` |
| Schedule label | 7 days → "Every day"; Mon–Fri → "Weekdays"; Sat+Sun → "Weekends"; none → "Not scheduled"; else "Mon, Wed, Fri" |
| Streak | consecutive scheduled days, ending today or yesterday, where the session was done. Unscheduled days don't break it. Overall streak = days with any study minutes. |
| Finish by (ETA) | `TargetDate` if set. Otherwise take lessons per scheduled day from the last 28 days and project the remaining lessons forward over scheduled days. Show "—" with no data. |
| Session status (today) | Done if done. Otherwise the first unfinished session with time ≥ now − 60 min is "Up next", later ones are "Later", and earlier ones are "Missed". |

## 4. Widgets

All six are dashboard widgets that can be added through "Edit widgets". Each one uses the card style above with an icon chip and an uppercase label in the header. Clicking a course anywhere opens the **detail panel** (section 5).

### 01 Course list ("LEARNING")
- Header right: "{done} of {scheduled} today".
- One row for each course, ordered by today's session time and then by title. Each row shows a colour dot, the title (ellipsis), and the % in the course colour. Under that are a 5px progress bar and a small line: "{done}/{total} lessons" on the left, "{schedule label} · {time}" on the right.
- Footer input: "Add a course, press Enter". It creates a course with that title, the next palette colour and a weekday 30-min schedule at 07:00. Then it opens the detail panel.
- Scrolls when there are more than about 5 rows, like Habits.

### 02 Focus card
- Shows one course at a time, with "‹ 1 of N ›" paging (accent circle buttons), like the book widget.
- Top row (clickable, opens the detail panel):
  - a cover tile (92×120) with the course tint background, a 1px border in the course colour, the monogram in large text and "{n} LEFT" at the bottom
  - the title, "Next: {lesson}" and "{schedule} at {time}"
  - an 84px progress ring with the % in the centre
- TODAY: "{min} / {goal} min" in large type, with − and + buttons (10 min steps) and a progress bar.
- LAST 7 DAYS · {sum} MIN: 7 vertical bars with day initials. A bar that met the goal is filled in the course colour, a partial day is the colour at about 60%, and a zero day is the track colour.
- Footer: the pager on the left and "{streak} day streak" on the right.
- Defaults to the next course scheduled today.

### 03 Today's sessions (timeline)
- Header: "TODAY · MON 21", with "{done min} of {goal min} min" and an accent progress bar for the day.
- A vertical timeline of today's scheduled courses, sorted by time. Each row has:
  - the time
  - a dot on the line (filled in the course colour when done, hollow otherwise)
  - a clickable card with the short name, a status badge and "{goal} min · {next lesson}"
  - a 44px round tick button with a border in the course colour, filled when done. It toggles `SessionCheck`.
- Badges: DONE (`#1F3A2F` / `#8FE0C0`), UP NEXT (accent / dark text), LATER (`#2A1F1A` / muted), MISSED (`#3A2420` / `#FFB3A0`).
- Footer note: "Chaathan walks in 10 min before each session." List any courses not scheduled today, for example "WPF is on weekends only, so it is not listed today."

### 04 Progress tiles
- A 3-column grid. Each course tile has a 64px ring with the %, the short name, a 7-day sparkline (100×24, course colour) and "{n} min this week".
- The last tile is a dashed "+ Add course" tile.

### 05 Study streak (heatmap)
- Three stats: the overall streak in days (accent), hours in the last 7 days, and total hours across all courses.
- A grid with 5 week rows (labelled with the Monday's date, such as "Dec 14") and 7 day columns (M–S). Each cell shows the total minutes that day across all courses:
  - 0 → `#2A1F1A`
  - under 40 → accent at 30%
  - under 80 → 55%
  - under 120 → 80%
  - 120 or more → full accent
- Today has a light outline. Future days are empty with an outline only. The tooltip shows "{n} min".
- Footer: "Mon 21 is today" and a Less → More legend.
- (Later: make the thresholds relative to the sum of daily goals.)

### 06 Calendar with lessons
- The same month grid as the existing calendar card (weeks start Monday, 6 rows, other-month days dimmed).
- Each day cell shows up to 5 coloured 5px dots, one for each course scheduled that weekday with `ShowInCalendar = true`. Today is filled with the accent. The selected day has an accent outline.
- Clicking a day selects it. Under the grid, an agenda for that day reads "{Weekday}, {Month} {d}" (plus " · Today"), then one row per session: a colour bar, the time, the short name and "{goal} min". Clicking a row opens the detail panel. With no sessions it shows "Nothing scheduled."
- **The main dashboard calendar card should also show these dots.** Add a setting "Show learning sessions in calendar", on by default.

## 5. Detail panel (opens on click)

This is a modal over the dashboard (dimmed `rgba(8,5,4,0.78)`), at most 1000px wide, scrollable, and closed with ✕ or Esc.

1. **Header:** a 56px monogram tile (tint and border), the title (28px Outfit), and "{done} of {total} lessons · {pct}% · Next: {lesson}". Close button on the right.
2. **Stat tiles (4):** TOTAL TIME (h), STREAK (days), TODAY ({min} / {goal} min) and FINISH BY (date).
3. **Charts row:**
   - **Time by module – pie/donut:**
     - 160px donut (outer radius 78, inner 52) with small gaps between segments
     - all segments use the course colour, at opacity 1.0, 0.72, 0.50 and 0.32 (so they differ in lightness, not hue)
     - total hours in the centre
     - legend: swatch, module name and hours
   - **Minutes per day · 14 days – line chart:**
     - a 3px line in the course colour with a 14% area fill and point markers
     - a dashed goal line with a "goal {n} min" key
     - the y max is max(goal, data) × 1.2
     - x labels: first day, middle and "Today"
     - each point's tooltip shows the date and minutes
4. **Daily schedule:**
   - 7 day toggle pills (M–S), filled in the course colour when on, with `aria-pressed`
   - a time picker and a minutes field (step 5)
   - a summary line, such as "Weekdays at 07:00 · 30 min"
   - toggles: **Show in calendar** and **Chaathan reminds me 10 min before**

   Changes save straight away and update widget 06, the calendar card and the reminder engine.

Optional extra tabs for later: Lessons (a checklist per module) and History (a table of logs).

## 6. Reminders (Chaathan companion)

- For each course with `RemindBefore` on, add a `ReminderDefinition` that fires at `Schedule.Time − 10 min` on `Schedule.Days`.
- Message: "Time for {ShortName}: {NextLesson} ({DurationMinutes} min)". Mood happy, pose walk. If the session is still not done 15 minutes after its start time, use pose peek.
- Done on the bubble = tick the session. Snooze = the usual 10 min.
- Missed (no response) → the session shows as MISSED in widget 03.

## 7. Sample data (matches the design)

| Course | Short | Colour | Lessons | Days | Time | Goal |
|---|---|---|---|---|---|---|
| MongoDB for Developers | MongoDB | #FF8A3D | 14/22 | Mon–Fri | 07:00 | 30 |
| C# and .NET 10 in depth | .NET 10 | #F5C04A | 9/30 | Mon, Wed, Fri | 21:00 | 45 |
| System design basics | System design | #4FC3B5 | 18/24 | Every day | 13:30 | 20 |
| Japanese for travel | Japanese | #FF6B9A | 26/40 | Every day | 18:00 | 15 |
| WPF desktop apps | WPF | #B48CFF | 3/16 | Sat, Sun | 10:00 | 60 |

Use these only for design-time data or tests. Ship with no courses and an empty-state card that says "Add your first course".

## 8. Build order

1. Core: the models, `LearningStore` and derived-value helpers (schedule label, streak, ETA, session status). Write unit tests in Chaathan.Tests first, using an injectable clock.
2. Detail panel and schedule editor (this is where courses get created and edited).
3. Widgets 01 Course list and 03 Today's sessions.
4. Widget 06 and the dots on the main calendar card.
5. Widgets 02, 04 and 05.
6. Reminder engine hook-up.

Charts: draw them with plain WPF `Path`/`Polyline` geometry (the maths is above), or use a light charting library if the project already has one. Don't add a heavy dependency just for these.

## 9. Acceptance checks

- Adding, editing and deleting a course updates all six widgets and the calendar without a restart.
- Turning a day on or off in the schedule changes the calendar dots for every matching weekday.
- Ticking a session in widget 03 marks it done in the course list count, the focus card and the streak.
- The ±10 min buttons update today's minutes, the 7-day bars, the heatmap and the line chart.
- With "Show in calendar" off, the course disappears from the calendar dots and agenda but stays in the other widgets.
- The reminder fires 10 minutes before each scheduled session, and the bubble's Done ticks the session.
- All text meets 4.5:1 contrast. Every control can be reached with Tab and has a name.
