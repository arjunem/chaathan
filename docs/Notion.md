# Notion sync

Notes, books, courses and projects sync **both ways** with the Chaathan page in Notion; the daily log and
the project time log are **pushed only** (time logged on the [mobile page](Mobile.md) is read);
the learning log is **read** (sessions from AI chats) and gets this PC's study minutes.

## Set up (once per PC)

1. In Notion, open Developer tools → **New connection** (Internal). Name it `Chaathan Sync`; capabilities: read, update, insert content.
2. On the Chaathan page: **•••** → **Connections** → add `Chaathan Sync`.
3. Copy the connection's token (starts with `ntn_`).
4. Dashboard → **Settings** (the gear in the top bar, or **Settings...** in the tray menu) → **Notion** →
   **Use token from clipboard**. The app reads the clipboard itself (the dashboard page
   never sees the token), checks it, keeps it encrypted (Windows DPAPI, `notion-token.bin`; never in
   `settings.json`) and syncs.

The app finds the databases on the page by title: **Chaathan Notes**, **Chaathan Books**,
**Chaathan Daily Log**, **Chaathan Devices**, and for the Knowledge tab **Chaathan Courses**,
**Chaathan Lessons** and **Chaathan Learning Log**, and for the Projects tab **Chaathan Projects** and
**Chaathan Time Log** (these five are optional: without them the rest still syncs). Don't rename them.

## How it works

- **Devices** names each machine: one row per PC (`Machine ID` = the id from `settings.json`, `Name` = the
  system name). Rename a PC in that table and new pages use the new name.
  Notes, Books and the Daily Log each carry a `System` column (the name) beside `Device` (the id); older rows get it on the next sync.
- **Notes** are one page per day and system, titled `2026-12-19 · PC-NAME`. Each note is a **to-do checkbox**
  inside that day's page (the day the note was made). Tick, retype, add or remove a to-do in Notion and the
  note follows; a note ticked, edited or deleted in the app changes its checkbox. Other blocks on the page are left alone.
- **Books** are rows with an `Item ID` (the journal item's id) and a `Device`.
- Sync runs 10 s after start, 3 s after any change made in the app (notes, reading, books, water, sleep, habits;
  a burst is one sync), every 5 minutes (to pick up edits made in Notion), and on **Sync now**.
- Newest change wins, the same rule as `Journal.Merge`. Notion stores edit times to the minute, so a row
  counts as "edited elsewhere" when its time differs from the one seen after our own last write.
- A book row or a to-do typed by hand in Notion is adopted as a new item.
- A deleted book syncs as a `Deleted` row; a deleted note removes its checkbox.
- The daily log has one row per device and day (last 30 days), so devices never overwrite each other.
  Water and reading are per-device logs, so these rows are a mirror: edits to them in Notion are not read back.
- State lives in `notion-sync.json` next to the journal; deleting it only makes the next sync compare everything.

## Projects

- **Projects** are rows matched by `Item ID`, like courses: newest change wins, and a row typed by hand in
  Notion is adopted. `Kind` is Work or Personal, `Status` is Active, Paused or Done, `Days` is a
  multi-select (Mon…Sun). `Time` is text ("14:00"); empty, or not a time, keeps the project off the calendar.
- To delete a project from Notion, tick `Deleted`: its timer stops and its notes become plain notes, as in the
  app. A row removed from the table instead is sent again.
- **Time Log** has one row per project, day and PC, with the day's minutes and notes, linked to its project.
  It covers today and the 30 days before. A PC's rows are a mirror: edits made there are not read back. When a
  project is deleted its rows stay as they were.
- Time logged on the [mobile page](Mobile.md) is a row per entry with `Device` = `phone`. Every PC reads those
  and counts them in its totals; one changed or deleted in Notion changes or goes on the PC too.
- The running timer (its time is sent once it stops), the working hours, a project's own daily working time and a note's link to its project
  stay on the PC. Time logged on another PC is in Notion, but isn't added to this PC's totals.

## Learning (the Knowledge tab)

- **Courses** are rows matched by `Item ID`, like books: newest change wins. A course typed by hand in
  Notion (or made by "Chaathan, new course" in a chat) is adopted. `Days` is a multi-select (Mon…Sun),
  `Time` is text ("07:00"), `Modules` is text: `Name:done/total; Name:done/total`.
- **Learning Log** rows are sessions. The app reads every row except its own minutes rows: date, minutes,
  module, lessons, source, takeaways, confidence, and links it to its course through the `Course` relation.
  It shows them in the course's detail panel (with a button that opens the row in Notion) and counts the
  minutes in the charts and the streak. Edits in Notion are read again; a deleted row leaves the journal.
- **Lessons** are the syllabus: rows matched by `Item ID`, linked to their course by the `Course` relation,
  grouped by `Section` and sorted by `Order`. `Status` is To do, Done or Skipped. They sync both ways,
  newest wins; a row without a course is left alone. With lessons, the course's `Lessons done`,
  `Lessons total`, `Next lesson` and `Modules` are worked out from them (skipped lessons leave the total)
  and written back to the course row.
- A log row's `Lessons completed` is history only: the lessons themselves are ticked. A log row's `Date`
  can be a range with times (start to end); the panel shows it as "07:05–07:45".
- The ±10 min buttons write **one row per course, day and PC** (`Source` = App, `Device` = this PC),
  updated as the minutes change. Other PCs read those rows; the PC that wrote them doesn't.
- Session ticks (✓) stay on the PC.
- The prompts for "Chaathan, save the plan" and "Chaathan, log it" are in [Learning-Log-Prompt.md](Learning-Log-Prompt.md).
