# Notion sync

Notes and books sync **both ways** with the Chaathan page in Notion; the daily log is **pushed only**.

## Set up (once per PC)

1. In Notion, open Developer tools → **New connection** (Internal). Name it `Chaathan Sync`; capabilities: read, update, insert content.
2. On the Chaathan page: **•••** → **Connections** → add `Chaathan Sync`.
3. Copy the connection's token (starts with `ntn_`).
4. Tray menu → **Notion sync** → **Use token from clipboard**. The app checks it, keeps it encrypted
   (Windows DPAPI, `notion-token.bin`; never in `settings.json`) and syncs.

The app finds four databases on the page by title: **Chaathan Notes**, **Chaathan Books**,
**Chaathan Daily Log**, **Chaathan Devices**. Don't rename them.

## How it works

- **Devices** names each machine: one row per PC (`Machine ID` = the id from `settings.json`, `Name` = the
  system name). Rename a PC in that table and new pages use the new name.
  Notes, Books and the Daily Log each carry a `System` column (the name) beside `Device` (the id); older rows get it on the next sync.
- **Notes** are one page per day and system, titled `2026-12-19 · PC-NAME`. Each note is a **to-do checkbox**
  inside that day's page (the day the note was made). Tick, retype, add or remove a to-do in Notion and the
  note follows; a note ticked, edited or deleted in the app changes its checkbox. Other blocks on the page are left alone.
- **Books** are rows with an `Item ID` (the journal item's id) and a `Device`.
- Sync runs 10 s after start, 3 s after any change made in the app (notes, reading, books, water, sleep, habits;
  a burst is one sync), every minute (to pick up edits made in Notion), and on **Sync now**.
- Newest change wins, the same rule as `Journal.Merge`. Notion stores edit times to the minute, so a row
  counts as "edited elsewhere" when its time differs from the one seen after our own last write.
- A book row or a to-do typed by hand in Notion is adopted as a new item.
- A deleted book syncs as a `Deleted` row; a deleted note removes its checkbox.
- The daily log has one row per device and day (last 30 days), so devices never overwrite each other.
  Water and reading are per-device logs, so these rows are a mirror: edits to them in Notion are not read back.
- State lives in `notion-sync.json` next to the journal; deleting it only makes the next sync compare everything.
