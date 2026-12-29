import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { beforeEach, test } from 'node:test';
import worker from '../src/worker.js';
import { to } from '../src/notion.js';
import { FakeNotion } from './fake-notion.js';
import { sample } from './sample.js';

const today = new Date().toISOString().slice(0, 10);
const long = '2000-01-01';
let f, token = 0;

async function call(method, path, body, { access = {}, headers = { 'x-chaathan': '1' }, env = { NOTION_TOKEN: 'good' } } = {}) {
  const res = await worker.fetch(new Request('https://x.test/api/' + path, { method, headers, body: body && JSON.stringify(body) }), env, { access });
  return { status: res.status, body: await res.json() };
}
const ok = async (...a) => { const r = await call(...a); assert.equal(r.status, 200, JSON.stringify(r.body)); return r.body; };
const state = () => ok('GET', 'state?today=' + today);

beforeEach(async () => {
  f = sample(today);
  globalThis.fetch = f.fetch;
  // The Worker remembers database ids per token: a call with another one makes it look again.
  await call('GET', 'state?today=' + today, undefined, { env: { NOTION_TOKEN: 'other' + token++ } });
  f.calls = [];
});

test('nothing is served without Cloudflare Access, the token or the write header', async () => {
  const bare = await worker.fetch(new Request('https://x.test/api/state?today=' + today), { NOTION_TOKEN: 'good' }, {});
  assert.equal(bare.status, 403);
  assert.equal((await call('GET', 'state?today=' + today, undefined, { env: {} })).status, 503);
  assert.equal((await call('POST', 'note', { text: 'Hi', date: today }, { headers: {} })).status, 403);
  assert.deepEqual(f.calls, []);
});

test('a rejected token says so and never shows it', async () => {
  const r = await call('GET', 'state?today=' + today, undefined, { env: { NOTION_TOKEN: 'secret-value' } });
  assert.equal(r.status, 502);
  assert.ok(!JSON.stringify(r.body).includes('secret-value'));
});

test('state adds up the week and puts lessons under their course', async () => {
  f.pageSize = 2; // results come in pages
  f.add('Chaathan Time Log', { Date: to.day(long), Minutes: to.number(999), Project: to.relation(f.of('Chaathan Projects')[0].id) });
  f.add('Chaathan Projects', { Name: to.title('Gone'), Deleted: to.check(true) });
  const s = await state();
  assert.deepEqual(s.projects.map((p) => [p.name, p.minutes, p.status]),
    [['Client portal', 420, 'Active'], ['API migration', 180, 'Active'], ['Chaathan', 90, 'Active'], ['Photo archive', 0, 'Paused'], ['Old website', 0, 'Done']]);
  assert.deepEqual(s.courses.map((c) => [c.name, c.minutes, c.lessons.length]), [['System design', 60, 8], ['Azure fundamentals', 30, 6], ['Spanish A2', 25, 3]]);
  assert.equal(s.courses[0].lessons[4].title, 'URL shortener');
});

test('missing databases leave the rest working', async () => {
  const notes = new FakeNotion(['Chaathan Notes']);
  globalThis.fetch = notes.fetch;
  await call('GET', 'state?today=' + today, undefined, { env: { NOTION_TOKEN: 'other' + token++ } });
  const s = await state();
  assert.deepEqual([s.projects, s.courses, s.canLogTime], [null, null, false]);
  assert.match((await call('POST', 'project', { id: randomUUID(), name: 'X' })).body.error, /Can't find "Chaathan Projects"/);
});

test('logged time is one phone row, even when sent twice, and can be undone', async () => {
  const [p] = (await state()).projects;
  const entry = { id: randomUUID(), project: p.page, date: today, minutes: 45, note: ' On the  train ' };
  const { page } = await ok('POST', 'time', entry);
  assert.equal((await ok('POST', 'time', entry)).page, page);
  const [row, ...more] = f.of('Chaathan Time Log').filter((r) => r.properties.Device.rich_text[0].plain_text === 'phone');
  assert.equal(more.length, 0);
  assert.equal(row.properties.Entry.title[0].plain_text, today + ' · Client portal · Phone');
  assert.equal(row.properties.Notes.rich_text[0].plain_text, 'On the train');
  assert.equal((await state()).projects[0].minutes, 465);
  await ok('DELETE', 'time/' + page);
  assert.equal((await state()).projects[0].minutes, 420);
});

test("a PC's row and a row of another table can't be removed", async () => {
  assert.equal((await call('DELETE', 'time/' + f.of('Chaathan Time Log')[0].id)).status, 400);
  assert.equal((await call('DELETE', 'time/' + f.of('Chaathan Projects')[0].id)).status, 404);
  assert.equal((await call('DELETE', 'note/' + randomUUID())).status, 404);
});

test('bad input is refused before anything is written', async () => {
  const [p] = (await state()).projects, base = { id: randomUUID(), project: p.page, date: today, minutes: 30 };
  const rows = f.rows.length;
  for (const bad of [{ minutes: 0 }, { minutes: 1.5 }, { minutes: 1441 }, { date: '2026-02-30' }, { date: long }, { id: 'x' }, { project: '../users' }])
    assert.equal((await call('POST', 'time', { ...base, ...bad })).status, 400, JSON.stringify(bad));
  assert.equal((await call('PATCH', 'project/..%2Fusers', { status: 'Done' })).status, 400);
  assert.equal((await call('POST', 'nothing', {})).status, 404);
  assert.equal(f.rows.length, rows);
});

test('a session has the shape the PC reads from the Learning Log', async () => {
  const [c] = (await state()).courses;
  const { page } = await ok('POST', 'session', { id: randomUUID(), course: c.page, date: today, minutes: 30, takeaway: 'Cache late', confidence: 4 });
  const q = f.rows.find((r) => r.id === page).properties;
  assert.deepEqual([q.Source.select.name, q.Minutes.number, q.Confidence.number, q['Key takeaways'].rich_text[0].plain_text, q.Course.relation[0].id],
    ['Phone', 30, 4, 'Cache late', c.page]);
  const plain = await ok('POST', 'session', { id: randomUUID(), course: c.page, date: today, minutes: 10 });
  assert.equal('Confidence' in f.rows.find((r) => r.id === plain.page).properties, false);
});

test('a lesson is ticked and unticked', async () => {
  const lesson = (await state()).courses[0].lessons[5];
  await ok('PATCH', 'lesson/' + lesson.page, { state: 'Done', date: today });
  const q = f.rows.find((r) => r.id === lesson.page).properties;
  assert.deepEqual([q.Status.select.name, q['Done on'].date.start], ['Done', today]);
  await ok('PATCH', 'lesson/' + lesson.page, { state: 'To do' });
  assert.equal(f.rows.find((r) => r.id === lesson.page).properties['Done on'].date, null);
});

test('a new project takes a free colour; undo marks it deleted; a PC project keeps its place', async () => {
  const made = await ok('POST', 'project', { id: randomUUID(), name: 'Garden', kind: 'Personal' });
  assert.deepEqual([made.name, made.kind, made.status, made.color], ['Garden', 'Personal', 'Active', '#FF8A3D']);
  await ok('PATCH', 'project/' + made.page, { deleted: true });
  assert.ok(!(await state()).projects.some((p) => p.name === 'Garden'));
  const [p] = (await state()).projects;
  assert.equal((await call('PATCH', 'project/' + p.page, { deleted: true })).status, 400);
  await ok('PATCH', 'project/' + p.page, { status: 'Paused' });
  assert.equal((await state()).projects[0].status, 'Paused');
});

test("notes: two on a day share the phone's page; tick, and remove", async () => {
  const a = await ok('POST', 'note', { text: 'First', date: today });
  await ok('POST', 'note', { text: 'Second', date: today });
  assert.equal(f.of('Chaathan Notes').length, 2); // the PC's page and the phone's
  await ok('PATCH', 'note/' + a.page, { done: true });
  let { notes } = await ok('GET', 'notes?today=' + today);
  assert.equal(notes.find((n) => n.text === 'First').done, true);
  await ok('DELETE', 'note/' + a.page);
  ({ notes } = await ok('GET', 'notes?today=' + today));
  assert.deepEqual(notes.map((n) => n.text).includes('First'), false);
});

test('a busy Notion is asked again; a create that broke off is not', async () => {
  let busy = 1;
  f.fail = (m, p) => (p === 'search' || p.includes('query')) && busy-- > 0 ? new Response('{}', { status: 429, headers: { 'retry-after': '0.01' } }) : null;
  await state();
  f.fail = (m, p) => (p === 'pages' ? new Response('{}', { status: 502 }) : null);
  f.calls = [];
  const course = f.of('Chaathan Courses')[0].id;
  assert.equal((await call('POST', 'session', { id: randomUUID(), course, date: today, minutes: 5 })).status, 502);
  assert.equal(f.calls.filter((c) => c === 'POST pages').length, 1);
});
