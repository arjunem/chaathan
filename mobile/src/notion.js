// The few Notion calls the mobile page needs. The PC app has the same in src/Chaathan.Core/NotionApi.cs.

const VERSION = '2025-09-03';

export class NotionError extends Error {
  constructor(message, status) { super(message); this.status = status; }
}

export class Notion {
  constructor(token) { this.token = token; }

  async send(method, path, body) {
    for (let attempt = 0; ; attempt++) {
      const res = await fetch('https://api.notion.com/v1/' + path, {
        method,
        headers: { authorization: 'Bearer ' + this.token, 'notion-version': VERSION, 'content-type': 'application/json' },
        body: body ? JSON.stringify(body) : undefined,
      });
      // Only calls that Notion turned away, or that change nothing, are sent again: a create is never doubled.
      const reads = method === 'GET' || path === 'search' || path.includes('/query');
      if (attempt < 3 && (res.status === 429 || (reads && res.status >= 500))) {
        await res.body?.cancel();
        await new Promise((r) => setTimeout(r, Math.min(Number(res.headers.get('retry-after')) || 1, 10) * 1000));
        continue;
      }
      const json = await res.json().catch(() => ({}));
      if (res.ok) return json;
      if (res.status === 401) throw new NotionError('Notion rejected the token. Set NOTION_TOKEN again.', 401);
      if (res.status === 404) throw new NotionError("Notion can't find that. It may have been deleted.", 404);
      throw new NotionError('Notion said ' + res.status + ': ' + (json.message || 'no details'), res.status);
    }
  }

  /** Every Chaathan database the connection can see: title in lower case → { id, props }. */
  async sources() {
    const found = {};
    let cursor;
    do {
      const r = await this.send('POST', 'search', {
        query: 'Chaathan', page_size: 100, start_cursor: cursor, filter: { property: 'object', value: 'data_source' },
      });
      for (const ds of r.results || []) {
        if (gone(ds)) continue;
        const title = (Array.isArray(ds.title) ? plain(ds.title) : ds.name || '').toLowerCase();
        found[title] ??= { id: ds.id, props: ds.properties || {} };
      }
      cursor = r.has_more ? r.next_cursor : undefined;
    } while (cursor);
    return found;
  }

  /** Every row. `only` names the properties to read, which keeps big tables small to parse. */
  async query(source, filter, only) {
    const ids = (only || []).map((n) => source.props[n]?.id).filter(Boolean);
    const pick = only && ids.length === only.length
      ? '?' + ids.map((id) => 'filter_properties=' + encodeURIComponent(decodeURIComponent(id))).join('&') : '';
    const rows = [];
    let cursor;
    do {
      const r = await this.send('POST', `data_sources/${source.id}/query${pick}`, { page_size: 100, filter, start_cursor: cursor });
      rows.push(...(r.results || []).filter((p) => !gone(p)));
      cursor = r.has_more ? r.next_cursor : undefined;
    } while (cursor);
    return rows;
  }

  create(source, properties) {
    return this.send('POST', 'pages', { parent: { type: 'data_source_id', data_source_id: source.id }, properties });
  }

  update(page, properties) { return this.send('PATCH', 'pages/' + page, { properties }); }

  /** The page, if it is a row of this database; else an error. */
  async rowOf(source, page) {
    const row = await this.send('GET', 'pages/' + page);
    if (gone(row) || bare(row.parent?.data_source_id) !== bare(source.id)) throw new NotionError("That isn't there any more.", 404);
    return row;
  }

  trash(page) { return this.send('PATCH', 'pages/' + page, { in_trash: true }); }

  async todos(page) {
    const list = [];
    let cursor;
    do {
      const r = await this.send('GET', `blocks/${page}/children?page_size=100` + (cursor ? '&start_cursor=' + encodeURIComponent(cursor) : ''));
      list.push(...(r.results || []).filter((b) => b.type === 'to_do' && !gone(b)));
      cursor = r.has_more ? r.next_cursor : undefined;
    } while (cursor);
    return list;
  }
}

const gone = (o) => o.archived === true || o.in_trash === true;
export const plain = (parts) => (parts || []).map((p) => p.plain_text ?? p.text?.content ?? '').join('').trim();
/** Notion ids come with and without dashes. */
export const bare = (id) => String(id || '').replaceAll('-', '').toLowerCase();

const words = (t) => (t ? [{ text: { content: t.slice(0, 2000) } }] : []);
export const to = {
  title: (t) => ({ title: words(t) }),
  text: (t) => ({ rich_text: words(t) }),
  number: (n) => ({ number: n }),
  check: (b) => ({ checkbox: b }),
  select: (s) => ({ select: s ? { name: s } : null }),
  day: (d) => ({ date: d ? { start: d } : null }),
  relation: (id) => ({ relation: [{ id }] }),
};
export const get = {
  text: (p, n) => plain(p[n]?.title || p[n]?.rich_text),
  number: (p, n) => p[n]?.number ?? 0,
  check: (p, n) => p[n]?.checkbox === true,
  select: (p, n) => p[n]?.select?.name || '',
  relation: (p, n) => bare(p[n]?.relation?.[0]?.id),
};
