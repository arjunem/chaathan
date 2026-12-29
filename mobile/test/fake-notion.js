// A stand-in for api.notion.com, for the tests and for trying the page without real data.
import { randomUUID } from 'node:crypto';

const withText = (v) => {
  const parts = v?.title || v?.rich_text;
  if (parts) for (const p of parts) p.plain_text = p.text.content;
  return v;
};

export class FakeNotion {
  constructor(tables) {
    this.sources = Object.fromEntries(tables.map((t) => [t, randomUUID()]));
    this.rows = []; this.calls = []; this.fail = null;
  }
  add(table, properties, blocks = []) {
    const row = { object: 'page', id: randomUUID(), in_trash: false, parent: { type: 'data_source_id', data_source_id: this.sources[table] }, properties: {} };
    for (const [k, v] of Object.entries(properties)) row.properties[k] = withText(structuredClone(v));
    row.blocks = blocks.map((b) => this.block(b.text, b.done));
    this.rows.push(row);
    return row;
  }
  block(text, done = false) {
    return { object: 'block', id: randomUUID(), type: 'to_do', to_do: { rich_text: [{ plain_text: text, text: { content: text } }], checked: done } };
  }
  of(table) { return this.rows.filter((r) => r.parent.data_source_id === this.sources[table] && !r.in_trash); }

  matches(row, f) {
    if (!f) return true;
    if (f.and) return f.and.every((x) => this.matches(row, x));
    const v = row.properties[f.property];
    if (f.rich_text) return (v?.rich_text || []).map((p) => p.plain_text).join('') === f.rich_text.equals;
    const day = v?.date?.start?.slice(0, 10) || '';
    return f.date.equals ? day === f.date.equals : day >= f.date.on_or_after;
  }

  fetch = async (url, init = {}) => {
    const { pathname, searchParams } = new URL(url);
    const path = pathname.replace('/v1/', ''), method = init.method || 'GET', body = init.body ? JSON.parse(init.body) : {};
    this.calls.push(method + ' ' + path);
    if (init.headers?.authorization !== 'Bearer good') return Response.json({ message: 'bad token' }, { status: 401 });
    const failure = this.fail?.(method, path);
    if (failure) return failure;
    const [kind, id, sub] = path.split('/');
    if (path === 'search') {
      return Response.json({ results: Object.entries(this.sources).map(([t, ds]) => ({
        id: ds, title: [{ plain_text: t }],
        properties: Object.fromEntries(['Project', 'Minutes', 'Lesson', 'Section', 'Order', 'Status', 'Course', 'Deleted'].map((k) => [k, { id: k + '%3A' }])),
      })) });
    }
    if (kind === 'data_sources') {
      const only = searchParams.getAll('filter_properties').map((x) => x.replace(':', ''));
      const found = this.rows.filter((r) => r.parent.data_source_id === id && !r.in_trash && this.matches(r, body.filter));
      const at = Number(body.start_cursor || 0), next = at + (this.pageSize || body.page_size);
      return Response.json({ has_more: next < found.length, next_cursor: String(next), results: found.slice(at, next).map(({ blocks, ...r }) => ({
        ...r, properties: only.length ? Object.fromEntries(Object.entries(r.properties).filter(([k]) => only.includes(k))) : r.properties,
      })) });
    }
    if (path === 'pages') {
      const table = Object.keys(this.sources).find((t) => this.sources[t] === body.parent.data_source_id);
      return Response.json(this.add(table, body.properties));
    }
    const missing = () => Response.json({ message: 'gone' }, { status: 404 });
    if (kind === 'pages') {
      const row = this.rows.find((r) => r.id === id);
      if (!row) return missing();
      if (body.in_trash) row.in_trash = true;
      for (const [k, v] of Object.entries(body.properties || {})) row.properties[k] = withText(v);
      return Response.json(row);
    }
    if (sub === 'children') {
      const row = this.rows.find((r) => r.id === id);
      if (!row) return missing();
      if (method === 'GET') return Response.json({ results: row.blocks });
      const made = body.children.map((c) => this.block(c.to_do.rich_text[0].text.content, c.to_do.checked));
      row.blocks.push(...made);
      return Response.json({ results: made });
    }
    const row = this.rows.find((r) => r.blocks.some((b) => b.id === id));
    if (!row) return missing();
    const block = row.blocks.find((b) => b.id === id);
    if (method === 'PATCH') Object.assign(block.to_do, body.to_do);
    if (method === 'DELETE') row.blocks.splice(row.blocks.indexOf(block), 1);
    return Response.json(block);
  };
}
