# Chaathan on the go

A small web page for a phone or tablet, to update projects, learning and notes away from the PC. It reads and
writes the same Notion databases the PC app syncs with ([Notion.md](Notion.md)), so the PC doesn't have to be on.

- **Projects**: log time (today or yesterday; pick minutes or type one total in hours and minutes), set Active / Paused / Done, add a project.
- **Learning**: tap a course to open it, tick lessons, log a session with minutes, confidence and a takeaway.
- **Notes**: add and tick notes. It shows the notes of the last 14 days (at most 15 day pages).
- **Theme**: the dashboard's 12 themes, remembered on each device.

The full screen button (Android, computers) hides the phone's own bar; a reopened app returns to it on the first tap.
iPhones don't let a page do that, so there is no button there. The page stays below the clock: going on behind it
(`black-translucent`) made the bottom bar jump when switching tabs.

Most changes can be undone for 8 seconds. The PC picks changes up within 5 minutes while Chaathan runs, or on **Sync now**.
Hours and minutes are this week's (from Monday), added up from Notion, so a timer still running on the PC isn't in them.
Water, sleep, habits and reading are not on the page: the PC only sends those to Notion.

## Set it up (once)

You need a Cloudflare account. The free plans are enough: Workers allows 100,000 requests a day, and Zero Trust (the
sign-in) 50 users. Cloudflare may ask for payment details when you first turn on Zero Trust, even on the free plan.

1. **Notion token.** In Notion's developer tools make a second internal connection, `Chaathan Phone` (read, update,
   insert content), and add it to the Chaathan page (**•••** → **Connections**). A connection of its own can be
   revoked without touching the PC. Copy its token.
2. **Deploy.** In the [Cloudflare dashboard](https://dash.cloudflare.com/?to=/:account/workers-and-pages), **Workers & Pages**:
   create a Worker by importing this Git repository. Name: `chaathan`. Root directory: `mobile` (not `mobile/*`). Build command: empty.
   Deploy command: `npx wrangler deploy`. Every push to `main` then deploys it.
   To deploy only when the page changes, set the build watch path to `mobile/*`.
3. **Sign-in.** Open the Worker → **Access** → **Protect this Worker behind Access** → **All traffic**. Policy:
   **Cloudflare account** (only members of your account). A long session, such as a month, means fewer sign-ins.
   Until this is on, the page opens but gives out no data.
4. **Token.** The Worker → **Settings** → **Variables and Secrets** → add `NOTION_TOKEN`, type **Secret**, and paste the
   token. Never put it in a file in the repository.
5. Open `https://chaathan.<your subdomain>.workers.dev` on the phone, sign in, and add it to the home screen.

The PC app must have the version that reads phone time (after 1.1.9) for time logged on the phone to count there.

**In the installed app:** it reads Notion again when you come back to it after 15 seconds or more, and on the refresh
button. When the Cloudflare sign-in runs out it says so, with a **Sign in** button. An iPhone keeps the installed app's
sign-in apart from the browser's, so sign in once inside the app too.

## How it works

```
mobile/public/   the page: plain HTML, CSS and JavaScript, no build step
mobile/src/      the Worker: index.js (serves the page), worker.js (what the page may ask), notion.js (Notion's API)
mobile/test/     tests with a stand-in for Notion
```

- **Private.** Cloudflare Access checks the sign-in before the Worker runs, and the Worker refuses every data request
  that didn't come through it (`ctx.access`). Cloudflare doesn't pass that on to a Worker with "static assets", so
  `index.js` serves the page's files itself; a new file in `public/` has to be added there. The Notion token stays in the Worker; the page never gets it.
- **What it writes** carries `Device` = `phone` (`NotionSync.PhoneId` in the app). Time and sessions are one row per
  entry; notes go into the phone's own day page. An entry sent twice, after a lost connection, still makes one row.
- **Undo** deletes the phone's own row, or marks a new project `Deleted`. It can't delete rows a PC made.

## Changing it

With Node installed, in `mobile/`: `npm test` runs the tests, and `npm run dev` opens the page at
<http://localhost:8787> with made-up data and no Notion. The colours in `public/themes.css` come from the dashboard's
`app.css`; change both.
