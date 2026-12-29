'use strict';
{
  const $ = (id) => document.getElementById(id);
  const ICONS = {
    check: 'M5 12.5l4.5 4.5L19 7.5', plus: 'M12 5v14M5 12h14', close: 'M6 6l12 12M18 6L6 18', back: 'M15 5l-7 7 7 7', next: 'M9 5l7 7-7 7', down: 'M5 9l7 7 7-7', up: 'M5 15l7-7 7 7',
    full: 'M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5', unfull: 'M9 4v5H4M20 9h-5V4M15 20v-5h5M4 15h5v5',
    refresh: 'M20 11a8 8 0 1 0-2.300 6M20 5v6h-6',
    theme: 'M12 3a9 9 0 1 0 0 18c1.5 0 2-1 1.6-2.2-.5-1.6.4-2.8 2-2.8H18a3 3 0 0 0 3-3c0-5.500-4-10-9-10zM7.500 11.500h.01M10 7.500h.01M14.500 7.500h.01',
  };
  const icon = (name, size = 18) => {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    for (const [k, v] of Object.entries({ width: size, height: size, viewBox: '0 0 24 24', fill: 'none', stroke: 'currentColor', 'stroke-width': 2.4, 'stroke-linecap': 'round', 'stroke-linejoin': 'round', 'aria-hidden': 'true' })) svg.setAttribute(k, v);
    svg.append(document.createElementNS('http://www.w3.org/2000/svg', 'path'));
    svg.firstChild.setAttribute('d', ICONS[name]);
    return svg;
  };
  /** An element. Everything from Notion goes in as text, never as markup. */
  const h = (tag, props, ...kids) => {
    const e = document.createElement(tag);
    for (const [k, v] of Object.entries(props || {})) {
      if (k === 'color') e.style.setProperty('--c', v);
      else if (k === 'width') e.style.width = v;
      else if (k.startsWith('on')) e.addEventListener(k.slice(2), v);
      else if (k === 'disabled' || k === 'hidden') e[k] = v;
      else if (v != null) e.setAttribute(k, v);
    }
    e.append(...kids.flat().filter((x) => x != null && x !== false));
    return e;
  };
  const button = (cls, label, onclick, props) => h('button', { type: 'button', class: cls, onclick, ...props }, label);

  // ---- dates: the phone's own day ----
  const iso = (d) => [d.getFullYear(), String(d.getMonth() + 1).padStart(2, '0'), String(d.getDate()).padStart(2, '0')].join('-');
  const day = (ago = 0) => { const d = new Date(); d.setDate(d.getDate() - ago); return iso(d); };
  const thisWeek = (d) => { const n = new Date(); n.setDate(n.getDate() - ((n.getDay() + 6) % 7)); return d >= iso(n); };
  const hm = (m) => { const a = Math.floor(m / 60), b = m % 60; return a && b ? `${a}h ${b}m` : a ? a + 'h' : b + 'm'; };
  const newId = () => crypto.randomUUID();

  // ---- the server ----
  const TIMEOUT = 25_000;
  class SignIn extends Error {}
  async function api(method, path, body) {
    let res;
    try {
      res = await fetch('/api/' + path, {
        // A phone can put the app to sleep in the middle of a call: give up on it and let it be tried again.
        signal: AbortSignal.timeout(TIMEOUT), method, redirect: 'manual', headers: { 'x-chaathan': '1', 'x-requested-with': 'XMLHttpRequest', ...(body ? { 'content-type': 'application/json' } : {}) },
        body: body ? JSON.stringify(body) : undefined,
      });
    } catch { throw new Error("Can't reach the server. Check your connection."); }
    if (res.type === 'opaqueredirect' || res.status === 401) throw new SignIn('Your sign-in ran out.');
    const json = await res.json().catch(() => ({}));
    if (!res.ok) throw new Error(json.error || 'Something went wrong (' + res.status + ').');
    return json;
  }
  let pending = 0, queue = Promise.resolve();
  /** Writes go one after another, in the order they were made. */
  function write(...args) {
    pending++;
    status('Saving…');
    const done = queue.then(() => api(...args));
    queue = done.catch(() => {});
    return done.then((r) => { if (--pending === 0) status('Saved to Notion', 'ok'); return r; },
      (e) => { pending--; if (e instanceof SignIn) signedOut(); else status('Not saved', 'bad'); throw e; });
  }
  function status(text, kind) {
    $('status').className = 'status' + (kind === 'bad' ? ' bad' : '');
    $('status').replaceChildren(...(kind === 'ok' ? [icon('check', 16)] : []), text);
  }
  /** The sign-in ran out: say so where it can't be missed. An installed app has no address bar to reload from. */
  function signedOut() {
    status('Signed out', 'bad');
    $('signin').hidden = false;
  }

  // ---- what is shown ----
  let data = null, notes = null, noteDays = 14, problem = '', noteProblem = '';
  let course = null, showDone = {}, unfolded = {}, draft = '', loadedAt = 0, changes = 0, stale = true, latest = 0;

  async function load() {
    if (pending) return;
    const before = changes, mine = ++latest; // of two loads at once, the later one counts
    stale = true;
    status(data ? 'Refreshing…' : 'Loading…');
    loadedAt = Date.now();
    try {
      const fresh = await api('GET', 'state?today=' + day());
      if (mine !== latest) return;
      $('signin').hidden = true;
      if (changes !== before) return; // something was changed meanwhile: that is newer than this answer
      [data, problem] = [fresh, ''];
      draw('projects', 'learning');
      const n = await api('GET', 'notes?today=' + day()).catch((e) => { if (e instanceof SignIn) throw e; noteProblem = e.message; });
      if (mine !== latest) return;
      stale = false;
      if (n && changes === before) { [notes, noteDays, noteProblem] = [n.notes, n.days, '']; }
      draw('notes');
      if (!pending) status('Up to date', 'ok');
    } catch (e) {
      if (mine !== latest) return;
      problem = e.message;
      if (e instanceof SignIn) signedOut(); else if (!pending) status('Not up to date', 'bad');
      draw();
    }
  }

  /** Makes a change here at once, sends it, and puts it back if Notion doesn't take it. */
  async function change(apply, revert, send, message, undo) {
    changes++;
    apply(); draw();
    toast(message, undo && (() => change(revert, apply, undo, 'Undone')));
    try { await send(); } catch (e) { changes++; revert(); draw(); toast(e.message); }
  }

  let toastTimer = 0;
  function toast(text, undo) {
    clearTimeout(toastTimer);
    $('toast').hidden = false;
    $('toast').replaceChildren(h('span', null, text), ...(undo ? [button('', 'Undo', () => { $('toast').hidden = true; undo(); })] : []));
    toastTimer = setTimeout(() => { $('toast').hidden = true; }, 8000);
  }

  function draw(...which) {
    const at = document.activeElement?.dataset?.key;
    for (const name of which.length ? which : ['projects', 'learning', 'notes']) $(name).replaceChildren(...views[name]());
    if (at) document.querySelector(`[data-key="${CSS.escape(at)}"]`)?.focus({ preventScroll: true });
  }

  const head = (title, right) => h('div', { class: 'head' }, h('h2', null, title), right && h('span', null, right));
  const empty = (text) => h('p', { class: 'empty' }, text);
  const bar = (part, props) => h('div', { class: 'bar', ...props }, h('i', { width: Math.min(100, Math.round(part * 100)) + '%' }));
  const ORDER = ['Active', 'Paused', 'Done'];
  const total = (list) => hm(list.reduce((a, x) => a + x.minutes, 0)) + ' this week';
  /** Active and paused ones, with the done ones behind a button. */
  function withDone(key, list, card) {
    const sorted = [...list].sort((a, b) => ORDER.indexOf(a.status) - ORDER.indexOf(b.status) || a.name.localeCompare(b.name));
    const done = sorted.filter((x) => x.status === 'Done');
    return [...sorted.filter((x) => x.status !== 'Done').map(card),
      ...(done.length ? [button('btn', (showDone[key] ? 'Hide done' : 'Show done') + ` (${done.length})`, () => { showDone[key] = !showDone[key]; draw(key); }, { 'data-key': 'done-' + key })] : []),
      ...(showDone[key] ? done.map(card) : [])];
  }

  const counted = (c) => c.lessons.filter((l) => l.state !== 'Skipped');
  const progress = (c) => {
    const list = counted(c);
    return c.lessons.length ? { done: list.filter((l) => l.state === 'Done').length, total: list.length, next: c.lessons.find((l) => l.state === 'To do') } : { done: c.done, total: c.total, text: c.next };
  };
  function setLesson(l) {
    const was = l.state, now = was === 'Done' ? 'To do' : 'Done';
    const send = (state) => () => write('PATCH', 'lesson/' + l.page, { state, date: state === 'Done' ? day() : undefined });
    change(() => { l.state = now; }, () => { l.state = was; }, send(now), (now === 'Done' ? 'Done: ' : 'Not done: ') + l.title, send(was));
  }

  const views = {
    projects() {
      if (!data) return [head('Projects'), empty(problem || 'Loading…')];
      if (!data.projects) return [head('Projects'), empty('Can’t find “Chaathan Projects” in Notion.')];
      return [
        head('Projects', total(data.projects)),
        ...withDone('projects', data.projects, (p) => h('div', { class: 'card' + (p.status === 'Done' ? ' done-item' : ''), color: p.color },
          h('div', { class: 'row' },
            h('button', { type: 'button', class: 'open row grow', onclick: () => openTime(p), 'data-key': 'p' + p.page },
              h('span', { class: 'pip' }), h('span', null, h('span', { class: 'name' }, p.name), h('span', { class: 'sub' }, p.kind + ' · ' + p.status))),
            button('btn add', [icon('plus'), 'Time'], () => openTime(p), { 'aria-label': 'Add time to ' + p.name, 'data-key': 't' + p.page })),
          h('div', { class: 'row' }, p.target > 0 && bar(p.minutes / 60 / p.target), h('span', { class: 'num' }, hm(p.minutes) + (p.target > 0 ? ` of ${p.target}h` : ' this week'))))),
        ...(data.projects.length ? [] : [empty('No projects yet.')]),
        button('btn', 'New project', openProject, { 'data-key': 'new' }),
      ];
    },
    learning() {
      if (!data) return [head('Learning'), empty(problem || 'Loading…')];
      if (!data.courses) return [head('Learning'), empty('Can’t find “Chaathan Courses” in Notion.')];
      const c = data.courses.find((x) => x.page === course);
      if (c) return courseView(c);
      return [
        head('Learning', total(data.courses)),
        ...withDone('learning', data.courses, (x) => {
          const p = progress(x), next = p.next?.title || p.text, open = !!unfolded[x.page];
          return h('div', { class: 'card', color: x.color },
            h('button', { type: 'button', class: 'open row', 'aria-expanded': String(open), onclick: () => { unfolded[x.page] = !open; draw('learning'); }, 'data-key': 'c' + x.page },
              h('span', { class: 'mono' }, x.monogram || x.name.slice(0, 2).toUpperCase()),
              h('span', { class: 'grow' }, h('span', { class: 'name' }, x.name), h('span', { class: 'sub' }, `${p.done} of ${p.total} lessons done` + (x.status === 'Active' ? '' : ' · ' + x.status))), icon(open ? 'up' : 'down', 20)),
            bar(p.total ? p.done / p.total : 0, { role: 'presentation' }),
            open && h('div', { class: 'row' },
              p.next && button('tick', icon('check', 20), () => setLesson(p.next), { 'aria-label': `Mark ${p.next.title} done`, 'data-key': 'n' + x.page }),
              h('span', { class: 'grow' }, next ? 'Next: ' + next : p.total ? 'All lessons done' : 'No lessons yet'),
              button('btn add', [icon('plus'), 'Log'], () => openSession(x), { 'aria-label': 'Log a session for ' + x.name, 'data-key': 's' + x.page })),
            open && x.lessons.length > 0 && button('btn', 'All lessons', () => { course = x.page; draw('learning'); scrollTo(0, 0); }, { 'aria-label': 'All lessons of ' + x.name, 'data-key': 'a' + x.page }));
        }),
        ...(data.courses.length ? [] : [empty('No courses yet. Add them on your PC or in Notion.')]),
      ];
    },
    notes() {
      const input = h('input', { id: 'draft', 'aria-label': 'New note', placeholder: 'Write a note', maxlength: 500, autocomplete: 'off', enterkeyhint: 'done', 'data-key': 'draft', oninput: (e) => { draft = e.target.value; } });
      input.value = draft;
      return [
        head('Notes'),
        h('form', { onsubmit: addNote }, input, h('button', { class: 'btn go', disabled: !notes }, 'Add')),
        notes?.length ? h('div', { class: 'card list notes' }, notes.map((n) => h('button', { type: 'button', class: 'item', 'aria-pressed': n.done, onclick: () => setNote(n), 'data-key': 'k' + (n.key || n.page) },
          h('i', null, n.done && icon('check', 16)), h('span', null, n.text)))) : empty(noteProblem || problem || (notes ? 'No notes yet.' : 'Loading…')),
        ...(notes ? [empty(`Notes from the last ${noteDays} days.`)] : []),
      ];
    },
  };

  function courseView(c) {
    const p = progress(c), sections = [];
    for (const l of c.lessons) {
      const last = sections.at(-1);
      if (last && last.name === l.section) last.list.push(l); else sections.push({ name: l.section, list: [l] });
    }
    return [
      h('div', { class: 'row' }, button('btn add', [icon('back'), 'Learning'], () => { course = null; draw('learning'); }, { 'data-key': 'back' })),
      head(c.title || c.name),
      h('div', { class: 'row' }, h('span', { class: 'grow' }, `${p.done} of ${p.total} lessons done`), button('btn go', 'Log a session', () => openSession(c), { 'data-key': 'log' })),
      ...sections.map((s) => h('div', { class: 'card list', color: c.color }, s.name && h('h3', null, s.name),
        s.list.map((l) => h('button', { type: 'button', class: 'item', 'aria-pressed': l.state === 'Done', onclick: () => setLesson(l), 'data-key': 'l' + l.page },
          h('i', null, l.state === 'Done' && icon('check', 16)), h('span', null, l.title + (l.state === 'Skipped' ? ' (skipped)' : '')))))),
      ...(c.lessons.length ? [] : [empty('This course has no lesson list in Notion.')]),
    ];
  }

  // ---- notes ----
  function setNote(n) {
    const was = n.done, send = (done) => async () => write('PATCH', 'note/' + n.page, { done });
    if (!n.page) return toast('Still saving that note. Try again in a moment.');
    change(() => { n.done = !was; }, () => { n.done = was; }, send(!was), was ? 'Note reopened' : 'Note done', send(was));
  }
  function addNote(e) {
    e.preventDefault();
    const text = draft.trim();
    if (!text || !notes) return;
    const n = { key: newId(), text, done: false, page: null };
    draft = '';
    change(() => { notes.unshift(n); }, () => { notes = notes.filter((x) => x !== n); if (!n.page) draft ||= text; },
      () => { n.saved = write('POST', 'note', { text, date: day() }).then((r) => { n.page = r.page; }); return n.saved; }, 'Note added',
      async () => { await n.saved; await write('DELETE', 'note/' + n.page); });
  }

  // ---- sheets ----
  const sheet = $('sheet');
  function openSheet(title, build, see) {
    $('toast').hidden = true;
    const body = h('div', { class: 'sheet' });
    const redraw = () => {
      const at = document.activeElement?.dataset?.key;
      body.replaceChildren(h('div', { class: 'row' }, h('h2', { id: 'sheet-title' }, title), button('btn round', icon('close'), () => sheet.close(), { 'aria-label': 'Close', 'data-key': 'close' })), ...build(redraw).filter(Boolean));
      if (at) body.querySelector(`[data-key="${CSS.escape(at)}"]`)?.focus({ preventScroll: true });
    };
    sheet.className = see ? 'see' : '';
    sheet.setAttribute('aria-labelledby', 'sheet-title');
    sheet.replaceChildren(body);
    redraw();
    sheet.showModal();
  }
  sheet.addEventListener('click', (e) => { if (e.target === sheet) sheet.close(); });

  const seg = (label, options, now, pick) => h('fieldset', { class: 'field' }, h('legend', null, label), h('div', { class: 'seg' },
    options.map((o) => button('', String(o), () => pick(o), { 'aria-pressed': o === now, 'data-key': label + o }))));
  const input = (label, form, key, max) => {
    const e = h('input', { maxlength: max, autocomplete: 'off', 'data-key': key, oninput: (x) => { form[key] = x.target.value; } });
    e.value = form[key];
    return h('label', { class: 'field' }, h('span', null, label), e);
  };
  const DAY = 24 * 60;
  const long = (m) => (m < 60 ? m + ' min' : hm(m));
  const saveLabel = (form) => (form.minutes ? 'Save ' + long(form.minutes) : 'Save');
  /** The minutes in the two boxes of a total ("1.5" or "1,5" hours is fine), or 0 when they don't make one. */
  const typed = ({ hours, mins }) => {
    const [a, b] = [hours, mins].map((v) => Number(v.trim().replace(',', '.')));
    const m = Math.round(a * 60 + b);
    return a >= 0 && b >= 0 && m >= 1 && m <= DAY ? m : 0;
  };
  const minutesPicker = (form, redraw) => {
    // The buttons and the typed total set the same minutes. Whichever was used last counts.
    const set = (m) => { form.minutes = form.picked = Math.max(5, Math.min(DAY, m)); form.hours = form.mins = ''; redraw(); };
    const count = h('b'), under = h('span');
    const show = () => { count.textContent = form.minutes || '–'; under.textContent = 'minutes' + (form.minutes >= 60 ? ` (${hm(form.minutes)})` : ''); };
    show();
    const box = (key, unit) => {
      const e = h('input', { inputmode: 'decimal', maxlength: 5, autocomplete: 'off', enterkeyhint: 'done', placeholder: '0', 'data-key': key, oninput: () => {
        form[key] = e.value;
        form.minutes = form.hours.trim() || form.mins.trim() ? typed(form) : form.picked;
        // Drawing the whole sheet again would close the phone's keyboard, so only what changed is set.
        show();
        for (const b of sheet.querySelectorAll('[data-key^="Quick pick"]')) b.setAttribute('aria-pressed', b.textContent === String(form.minutes));
        sheet.querySelector('[data-key="save"]').textContent = saveLabel(form);
      } });
      e.value = form[key];
      return h('label', null, e, unit);
    };
    return [
      h('div', { class: 'row count' }, button('btn', '−', () => set((form.minutes || form.picked) - 5), { 'aria-label': '5 minutes less', 'data-key': 'less' }),
        h('p', { 'aria-live': 'polite' }, count, under), button('btn', '+', () => set((form.minutes || form.picked) + 5), { 'aria-label': '5 minutes more', 'data-key': 'more' })),
      seg('Quick pick', [15, 30, 45, 60, 90], form.minutes, set),
      h('fieldset', { class: 'field' }, h('legend', null, 'Or type the total'), h('div', { class: 'total' }, box('hours', 'hours'), box('mins', 'min'))),
      seg('Day', ['Today', 'Yesterday'], form.day, (d) => { form.day = d; redraw(); }),
    ];
  };
  /** Sends the sheet. It stays open, as filled in, until Notion has it; a second try can't log twice. */
  const saver = (form, label, redraw, send) => [
    form.error && h('p', { class: 'error', role: 'alert' }, form.error),
    button('btn go save', form.busy ? 'Saving…' : label, async () => {
      if (form.busy) return;
      Object.assign(form, { busy: true, error: '' }); redraw();
      changes++;
      try { await send(); changes++; if (current === form) sheet.close(); draw(); } catch (e) { form.error = e.message; }
      form.busy = false;
      if (current === form && sheet.open) redraw();
    }, { disabled: form.busy, 'data-key': 'save' }),
  ];
  let current = null;

  /** Logs minutes on a project or course, with an undo. */
  async function logMinutes(form, item, kind, body) {
    const date = day(form.day === 'Yesterday' ? 1 : 0), minutes = form.minutes;
    if (!minutes) throw new Error('Type a total between 1 minute and 24 hours.');
    const add = (by) => { if (thisWeek(date)) item.minutes += by; };
    const { page } = await write('POST', kind, { id: form.id, date, minutes, ...body });
    add(minutes);
    toast(`Logged ${long(minutes)} to ${item.name}`, () => {
      changes++; add(-minutes); draw();
      write('DELETE', `${kind}/${page}`).then(() => toast('Undone'), (e) => { changes++; add(minutes); draw(); toast(e.message); });
    });
  }

  function openTime(p) {
    const form = current = { id: newId(), minutes: 45, picked: 45, hours: '', mins: '', day: 'Today', note: '' };
    openSheet(p.name, (redraw) => [
      ...(data.canLogTime && p.status !== 'Done' ? [...minutesPicker(form, redraw), input('What did you do? (optional)', form, 'note', 500),
        ...saver(form, saveLabel(form), redraw, () => logMinutes(form, p, 'time', { project: p.page, note: form.note }))]
        : [empty(data.canLogTime ? 'This project is done. Make it active to log time.' : 'Can’t find “Chaathan Time Log” in Notion.')]),
      seg('Project status (saves when tapped)', ORDER, p.status, (s) => {
        if (s === p.status) return;
        const was = p.status, send = (v) => () => write('PATCH', 'project/' + p.page, { status: v });
        change(() => { p.status = s; }, () => { p.status = was; }, send(s), `${p.name}: ${s}`, send(was));
        redraw();
      }),
    ]);
  }

  function openSession(c) {
    const form = current = { id: newId(), minutes: 30, picked: 30, hours: '', mins: '', day: 'Today', takeaway: '', confidence: null };
    openSheet(c.name, (redraw) => (data.canLogStudy ? [
      ...minutesPicker(form, redraw),
      seg('How sure do you feel? (1 to 5, optional)', [1, 2, 3, 4, 5], form.confidence, (v) => { form.confidence = form.confidence === v ? null : v; redraw(); }),
      input('Key takeaway (optional)', form, 'takeaway', 500),
      ...saver(form, saveLabel(form), redraw, () => logMinutes(form, c, 'session', { course: c.page, takeaway: form.takeaway, confidence: form.confidence })),
    ] : [empty('Can’t find “Chaathan Learning Log” in Notion.')]));
  }

  function openProject() {
    const form = current = { id: newId(), name: '', kind: 'Personal' };
    openSheet('New project', (redraw) => [
      input('Name', form, 'name', 60),
      seg('Kind', ['Work', 'Personal'], form.kind, (k) => { form.kind = k; redraw(); }),
      ...saver(form, 'Add project', redraw, async () => {
        const name = form.name.trim();
        if (!name) throw new Error('Give the project a name.');
        const p = await write('POST', 'project', { id: form.id, name, kind: form.kind });
        data.projects.push(p);
        const without = () => { data.projects = data.projects.filter((x) => x !== p); };
        toast('Added ' + p.name, () => {
          changes++; without(); draw();
          write('PATCH', 'project/' + p.page, { deleted: true }).then(() => toast('Undone'), (e) => { changes++; data.projects.push(p); draw(); toast(e.message); });
        });
      }),
    ]);
  }

  const openThemes = () => openSheet('Theme', (redraw) => [h('div', { class: 'themes' }, THEMES.map((t) =>
    button('', [h('div', { class: 'swatch', 'data-theme': t }, h('span')), t[0].toUpperCase() + t.slice(1)], () => { setTheme(t, true); redraw(); },
      { 'aria-pressed': t === document.documentElement.dataset.theme, 'data-key': t })))], true);

  // ---- start ----
  function pickTab(tab) {
    document.body.dataset.tab = tab;
    course = null;
    document.querySelector('nav').replaceChildren(...['projects', 'learning', 'notes'].map((t) =>
      button('', t[0].toUpperCase() + t.slice(1), () => { pickTab(t); draw('learning'); scrollTo(0, 0); }, { 'aria-pressed': t === tab, 'data-key': 'tab-' + t })));
  }
  $('theme').append(icon('theme', 20));
  $('theme').addEventListener('click', openThemes);
  // Full screen hides the phone's own bar. An iPhone has no such thing for a page, and on an iPad scrolling down ends it.
  if (document.fullscreenEnabled && !('standalone' in navigator)) {
    const root = document.documentElement, remember = (on) => { try { localStorage.setItem('full', on ? '1' : ''); } catch { /* private window */ } };
    const enter = () => root.requestFullscreen({ navigationUI: 'hide' });
    const show = () => {
      const on = !!document.fullscreenElement;
      $('full').replaceChildren(icon(on ? 'unfull' : 'full', 20));
      $('full').setAttribute('aria-pressed', on);
      // What goes full screen last lies on top: put an open sheet back above the page.
      if (on && sheet.open) { const at = document.activeElement; sheet.close(); sheet.showModal(); at?.focus({ preventScroll: true }); }
    };
    $('full').hidden = false;
    show();
    document.addEventListener('fullscreenchange', show);
    $('full').addEventListener('click', () => {
      const on = !document.fullscreenElement;
      remember(on);
      (on ? enter() : document.exitFullscreen()).catch(() => toast('This phone did not allow full screen.'));
    });
    // Phones only allow it after a tap, so a reopened app goes back to it on the first one.
    let was = '';
    try { was = localStorage.getItem('full'); } catch { /* no storage */ }
    if (was) document.addEventListener('click', (e) => { if (!$('full').contains(e.target) && !document.fullscreenElement) enter().catch(() => {}); }, { once: true, capture: true });
  }
  $('refresh').append(icon('refresh', 20));
  $('refresh').addEventListener('click', load);
  $('status').addEventListener('click', load);
  // Opening the address itself, and not a call from the page, is what brings up Cloudflare's sign-in.
  $('signin').querySelector('button').addEventListener('click', () => location.assign('/?signin=' + Date.now()));
  if (location.search) history.replaceState(null, '', '/');
  // Coming back to the app reads Notion again: at once if the last try failed, else after 15 seconds away.
  // Not while something is being typed or filled in.
  const wake = () => {
    if (document.hidden || sheet.open || document.activeElement?.id === 'draft') return;
    if (Date.now() - loadedAt > (stale ? 2_000 : 15_000)) load();
  };
  document.addEventListener('visibilitychange', wake);
  for (const event of ['pageshow', 'focus', 'online']) addEventListener(event, wake);
  pickTab('projects');
  draw();
  load();
}
