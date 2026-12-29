// Chaathan on the go: the mobile page's own small server. It keeps the Notion token, and reads and
// writes the same databases the PC app syncs with (docs/Notion.md). What it makes carries
// Device = "phone", which the PC app knows (NotionSync.PhoneId).

import { Notion, NotionError, bare, get, plain, to } from './notion.js';

const PHONE = 'phone', SYSTEM = 'Phone';
const COLORS = ['#5B8DEF', '#4FC3B5', '#F5C04A', '#FF6B9A', '#B48CFF', '#FF8A3D']; // Project.Palette
const COURSE_COLOR = '#FF8A3D';
const STATUSES = ['Active', 'Paused', 'Done'];
const NOTE_DAYS = 14, NOTE_PAGES = 15; // a request may make 50 calls on the free plan
const NAMES = {
  projects: 'Chaathan Projects', time: 'Chaathan Time Log', courses: 'Chaathan Courses',
  lessons: 'Chaathan Lessons', log: 'Chaathan Learning Log', notes: 'Chaathan Notes',
};

class Bad extends Error {}
const need = (ok, message) => { if (!ok) throw new Bad(message); };

export default {
  async fetch(request, env, ctx) {
    const url = new URL(request.url);
    if (!url.pathname.startsWith('/api/')) return reply({ error: 'Not found' }, 404);
    // Fail closed: without Cloudflare Access in front, nobody gets anything.
    if (!ctx.access) return reply({ error: 'Turn on Cloudflare Access for this Worker first (docs/Mobile.md).', code: 'no_access' }, 403);
    if (!env.NOTION_TOKEN) return reply({ error: 'NOTION_TOKEN is not set (docs/Mobile.md).' }, 503);
    // Another site can't add this header, so it can't write with your sign-in.
    if (request.method !== 'GET' && request.headers.get('x-chaathan') !== '1') return reply({ error: 'Not allowed' }, 403);
    try {
      const body = request.method === 'POST' || request.method === 'PATCH' ? await request.json().catch(() => null) : {};
      need(body && typeof body === 'object', 'Send JSON.');
      const [, , what, id] = url.pathname.split('/');
      need(id === undefined || /^[0-9a-f]{32}$/.test(bare(id)), 'That id is not valid.');
      const route = routes[request.method + ' ' + what + (id === undefined ? '' : '/id')];
      if (!route) return reply({ error: 'Not found' }, 404);
      const n = new Notion(env.NOTION_TOKEN);
      return reply(await route({ n, body, id, today: url.searchParams.get('today'), db: (name) => source(n, env, name) }));
    } catch (e) {
      if (e instanceof Bad) return reply({ error: e.message }, 400);
      if (e instanceof NotionError) return reply({ error: e.message }, e.status === 404 ? 404 : 502);
      console.error(e);
      return reply({ error: 'Something went wrong.' }, 500);
    }
  },
};

const reply = (data, status = 200) => Response.json(data, { status, headers: { 'cache-control': 'no-store' } });

// ---- the databases, found by title and remembered while this Worker lives ----

let known = null; // { token, at, map }
async function all(n, env) {
  if (!known || known.token !== env.NOTION_TOKEN || Date.now() - known.at > 3600_000) {
    known = { token: env.NOTION_TOKEN, at: Date.now(), map: n.sources() };
    known.map.catch(() => { known = null; });
  }
  return known.map;
}
async function source(n, env, name) {
  const found = (await all(n, env))[NAMES[name].toLowerCase()];
  if (!found) {
    known = null; // look again next time: it may just have been shared
    throw new NotionError(`Can't find "${NAMES[name]}" in Notion. Share the Chaathan page with the connection.`, 400);
  }
  return found;
}
/** Null in place of an error, for a database that isn't there. */
const maybe = (promise) => promise.catch((e) => { if (e.status === 400 && e.message.startsWith("Can't find")) return null; throw e; });

// ---- checking what the page sends ----

const text = (v, max) => String(v ?? '').replace(/\s+/g, ' ').trim().slice(0, max);
const date = (v) => {
  const ok = /^\d{4}-\d\d-\d\d$/.test(v || '') && !Number.isNaN(Date.parse(v)) && new Date(v).toISOString().slice(0, 10) === v;
  need(ok, 'That date is not valid.');
  // "Today" is the phone's, which can be a day either side of the server's.
  const ago = Math.round((Date.parse(new Date().toISOString().slice(0, 10)) - Date.parse(v)) / 86400_000);
  need(ago >= -1 && ago <= 31, 'Pick a day in the last 30 days.');
  return v;
};
const minutes = (v) => { need(Number.isInteger(v) && v >= 1 && v <= 1440, 'Minutes must be 1 to 1440.'); return v; };
const uuid = (v) => { need(/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/.test(v || ''), 'That id is not valid.'); return v; };
const pageId = (v) => { need(/^[0-9a-f]{32}$/.test(bare(v)), 'That id is not valid.'); return v; };
const shift = (day, by) => new Date(Date.parse(day) + by * 86400_000).toISOString().slice(0, 10);
const monday = (day) => shift(day, -((new Date(day).getUTCDay() + 6) % 7));

const color = (v, other) => (/^#[0-9a-f]{6}$/i.test(v) ? v.toUpperCase() : other);
const live = (rows, name) => rows.filter((r) => !get.check(r.properties, 'Deleted') && get.text(r.properties, name));
const since = (day) => ({ property: 'Date', date: { on_or_after: day } });
const status = (p) => (STATUSES.includes(get.select(p, 'Status')) ? get.select(p, 'Status') : 'Active');

/** A page sent twice (a retry after a lost answer) makes one row. */
async function createOnce(n, db, id, properties) {
  const [there] = await n.query(db, { property: 'Item ID', rich_text: { equals: id } });
  return there || n.create(db, { ...properties, 'Item ID': to.text(id), Device: to.text(PHONE) });
}

/** Minutes per project or course page. */
function sums(rows, relation) {
  const by = {};
  for (const { properties: p } of rows) {
    const id = get.relation(p, relation);
    by[id] = (by[id] || 0) + Math.max(0, get.number(p, 'Minutes'));
  }
  return by;
}

const readProject = (r, spent = 0) => ({
  page: r.id, name: get.text(r.properties, 'Name'), status: status(r.properties),
  kind: get.select(r.properties, 'Kind') === 'Personal' ? 'Personal' : 'Work',
  color: color(get.text(r.properties, 'Color'), COLORS[0]), target: get.number(r.properties, 'Weekly hours'), minutes: spent,
});

async function removeOwn({ n, id, db }, name) {
  const row = await n.rowOf(await db(name), id);
  need(get.text(row.properties, 'Device') === PHONE, 'Only entries made on the phone can be undone here.');
  await n.trash(id);
  return { ok: true };
}

const routes = {
  async 'GET state'({ n, db, today }) {
    const from = monday(date(today));
    const [projects, time, courses, lessons, log] = await Promise.all(['projects', 'time', 'courses', 'lessons', 'log'].map((d) => maybe(db(d))));
    const rows = (d, filter, only) => (d ? n.query(d, filter, only) : []);
    const [p, t, c, l, s] = await Promise.all([
      rows(projects), rows(time, since(from), ['Project', 'Minutes']), rows(courses),
      rows(lessons, undefined, ['Lesson', 'Section', 'Order', 'Status', 'Course', 'Deleted']), rows(log, since(from), ['Course', 'Minutes']),
    ]);
    const spent = sums(t, 'Project'), studied = sums(s, 'Course');
    const syllabus = {};
    for (const r of live(l, 'Lesson')) {
      const state = get.select(r.properties, 'Status');
      (syllabus[get.relation(r.properties, 'Course')] ??= []).push({
        page: r.id, title: get.text(r.properties, 'Lesson'), section: get.text(r.properties, 'Section'),
        order: get.number(r.properties, 'Order'), state: ['Done', 'Skipped'].includes(state) ? state : 'To do',
      });
    }
    return {
      projects: projects && live(p, 'Name').map((r) => readProject(r, spent[bare(r.id)])),
      canLogTime: !!time,
      canLogStudy: !!log,
      courses: courses && live(c, 'Title').map(({ id, properties: q }) => ({
        page: id, name: get.text(q, 'Short name') || get.text(q, 'Title'), title: get.text(q, 'Title'), monogram: get.text(q, 'Monogram'),
        color: color(get.text(q, 'Color'), COURSE_COLOR), status: status(q), minutes: studied[bare(id)] || 0,
        // For a course without lesson rows, what the PC wrote down for it.
        done: get.number(q, 'Lessons done'), total: get.number(q, 'Lessons total'), next: get.text(q, 'Next lesson'),
        lessons: (syllabus[bare(id)] || []).sort((a, b) => a.order - b.order),
      })),
    };
  },

  async 'GET notes'({ n, db, today }) {
    const pages = (await n.query(await db('notes'), since(shift(date(today), -NOTE_DAYS + 1))))
      .sort((a, b) => (b.properties.Date?.date?.start || '').localeCompare(a.properties.Date?.date?.start || '')).slice(0, NOTE_PAGES);
    const lists = [];
    for (let i = 0; i < pages.length; i += 3) lists.push(...await Promise.all(pages.slice(i, i + 3).map((p) => n.todos(p.id))));
    return { days: NOTE_DAYS, notes: lists.flatMap((list) => list.reverse()).map(readNote).filter((x) => x.text) };
  },

  async 'POST time'({ n, db, body }) {
    const [id, day, min, note] = [uuid(body.id), date(body.date), minutes(body.minutes), text(body.note, 500)];
    const project = await n.rowOf(await db('projects'), pageId(body.project));
    const row = await createOnce(n, await db('time'), id, {
      Entry: to.title(`${day} · ${get.text(project.properties, 'Name')} · ${SYSTEM}`), Date: to.day(day), Minutes: to.number(min),
      Notes: to.text(note), Project: to.relation(project.id), System: to.text(SYSTEM),
    });
    return { page: row.id };
  },
  'DELETE time/id': (x) => removeOwn(x, 'time'),

  async 'POST session'({ n, db, body }) {
    const [id, day, min] = [uuid(body.id), date(body.date), minutes(body.minutes)];
    need(body.confidence == null || [1, 2, 3, 4, 5].includes(body.confidence), 'Confidence is 1 to 5.');
    const course = await n.rowOf(await db('courses'), pageId(body.course));
    const name = get.text(course.properties, 'Short name') || get.text(course.properties, 'Title');
    const row = await createOnce(n, await db('log'), id, {
      Session: to.title(`${day} · ${name} · ${SYSTEM}`), Date: to.day(day), Course: to.relation(course.id), Minutes: to.number(min),
      Source: to.select(SYSTEM), 'Key takeaways': to.text(text(body.takeaway, 500)),
      ...(body.confidence == null ? {} : { Confidence: to.number(body.confidence) }),
    });
    return { page: row.id };
  },
  'DELETE session/id': (x) => removeOwn(x, 'log'),

  async 'POST project'({ n, db, body }) {
    const [id, name] = [uuid(body.id), text(body.name, 60)];
    need(name, 'Give the project a name.');
    const projects = await db('projects');
    const used = live(await n.query(projects), 'Name').map((r) => color(get.text(r.properties, 'Color'), COLORS[0]));
    const row = await createOnce(n, projects, id, {
      Name: to.title(name), Kind: to.select(body.kind === 'Work' ? 'Work' : 'Personal'), Status: to.select('Active'),
      Color: to.text(COLORS.find((c) => !used.includes(c)) || COLORS[used.length % COLORS.length]),
      'Weekly hours': to.number(0), 'Block minutes': to.number(60), System: to.text(SYSTEM),
    });
    return readProject(row);
  },
  async 'PATCH project/id'({ n, db, id, body }) {
    need(body.deleted === true || STATUSES.includes(body.status), 'Nothing to change.');
    const row = await n.rowOf(await db('projects'), id);
    // Undoing a new project marks it, as the PC app does: a PC that already has it lets go of it too.
    if (body.deleted) need(get.text(row.properties, 'Device') === PHONE, 'Delete this project on your PC.');
    await n.update(id, body.deleted ? { Deleted: to.check(true) } : { Status: to.select(body.status), Device: to.text(PHONE), System: to.text(SYSTEM) });
    return { ok: true };
  },

  async 'PATCH lesson/id'({ n, db, id, body }) {
    need(['To do', 'Done', 'Skipped'].includes(body.state), 'Nothing to change.');
    const day = body.state === 'Done' ? date(body.date) : null;
    await n.rowOf(await db('lessons'), id);
    await n.update(id, { Status: to.select(body.state), 'Done on': to.day(day), Device: to.text(PHONE) });
    return { ok: true };
  },

  async 'POST note'({ n, db, body }) {
    const [words, day] = [text(body.text, 500), date(body.date)];
    need(words, 'Write something first.');
    const notes = await db('notes');
    const [there] = await n.query(notes, { and: [
      { property: 'Date', date: { equals: day } }, { property: 'Device', rich_text: { equals: PHONE } },
    ] });
    const page = there || await n.create(notes, {
      Day: to.title(`${day} · ${SYSTEM}`), Date: to.day(day), Device: to.text(PHONE), System: to.text(SYSTEM),
    });
    const made = await n.send('PATCH', `blocks/${page.id}/children`, {
      children: [{ object: 'block', type: 'to_do', to_do: { rich_text: to.text(words).rich_text, checked: false } }],
    });
    return readNote(made.results[0]);
  },
  async 'PATCH note/id'({ n, id, body }) {
    need(typeof body.done === 'boolean', 'Nothing to change.');
    await todo(n, id);
    await n.send('PATCH', 'blocks/' + id, { to_do: { checked: body.done } });
    return { ok: true };
  },
  async 'DELETE note/id'({ n, id }) {
    await todo(n, id);
    await n.send('DELETE', 'blocks/' + id);
    return { ok: true };
  },
};

const readNote = (b) => ({ page: b.id, text: plain(b.to_do.rich_text), done: b.to_do.checked === true });
async function todo(n, id) { need((await n.send('GET', 'blocks/' + id)).type === 'to_do', 'That is not a note.'); }
