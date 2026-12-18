// Chaathan dashboard page. It holds no data of its own: C# sends a snapshot, the page draws it
// and sends back small commands ({"type":"water.add","delta":1}). Text from the data is always
// escaped; there are no inline scripts.
'use strict';
(() => {
  const host = window.chrome && window.chrome.webview;
  const S = { snap: null, tab: 'today', edit: false, monthOffset: 0, weekOffset: 0, dragId: null, editing: null, clearKey: null,
    win: { floating: false, screens: 1 } };
  const $ = (id) => document.getElementById(id);
  const post = (type, data) => host && host.postMessage(JSON.stringify({ type, ...(data || {}) }));
  const esc = (v) => String(v ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const cap = (t) => t[0].toUpperCase() + t.slice(1);
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

  const ICON = {
    cal: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="3" y="5" width="18" height="16" rx="3"/><path d="M3 10h18M8 3v4M16 3v4"/></svg>',
    list: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M9 6h11M9 12h11M9 18h11M4 6h.01M4 12h.01M4 18h.01"/></svg>',
    drop: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 3s6 7 6 11a6 6 0 0 1-12 0c0-4 6-11 6-11z"/></svg>',
    moon: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M20 14A8 8 0 1 1 10 4a6 6 0 0 0 10 10z"/></svg>',
    book: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M4 5a2 2 0 0 1 2-2h13v16H6a2 2 0 0 0-2 2zM4 21V5"/></svg>',
    loop: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M21 12a9 9 0 1 1-3-6.7M21 4v5h-5"/></svg>',
    chart: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M4 20V10M10 20V4M16 20v-7M22 20H2"/></svg>',
    star: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 3l2.7 5.6 6.3.9-4.5 4.4 1 6.1L12 17l-5.5 3 1-6.1L3 9.5l6.3-.9z"/></svg>',
    grid: '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/></svg>',
    tick: '<svg viewBox="0 0 24 24" fill="none" stroke-width="3.5"><path d="M5 12l5 5 9-10"/></svg>',
    resize: '<svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4"><path d="M14 4h6v6M10 20H4v-6M20 4l-7 7M4 20l7-7"/></svg>',
    pen: '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2"><path d="M4 20h4L19 9a2.8 2.8 0 0 0-4-4L4 16z"/></svg>',
    min: '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4"><path d="M5 12h14"/></svg>',
    float: '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2"><rect x="8" y="3" width="13" height="13" rx="2"/><path d="M16 16v3a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-9a2 2 0 0 1 2-2h3"/></svg>',
    full: '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2"><rect x="4" y="4" width="16" height="16" rx="2"/></svg>',
    screen: '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2"><rect x="2" y="4" width="13" height="10" rx="1.5"/><path d="M6 18h5M8.5 14v4M17 9h5M19.5 6.5 22 9l-2.5 2.5"/></svg>',
  };
  const SIZE_NAMES = { '1x1': 'Small', '2x1': 'Wide', '1x2': 'Tall', '2x2': 'Large', '3x2': 'Big', '4x1': 'Strip', '4x2': 'Full' };
  const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

  const head = (icon, title, right = '') =>
    `<div class="head"><span class="chip" aria-hidden="true">${ICON[icon]}</span><span class="lbl">${esc(title)}</span>${right ? `<div class="right">${right}</div>` : ''}</div>`;
  const check = (done, act, id, label) =>
    `<button class="check" role="checkbox" aria-checked="${done}" data-act="${act}" data-id="${esc(id)}" aria-label="${esc(label)}">${ICON.tick}</button>`;
  const ring = (pct, label, size) => {
    const r = size / 2 - 12, c = 2 * Math.PI * r, on = c * clamp(pct, 0, 100) / 100;
    return `<div class="ring" style="width:${size}px;height:${size}px"><svg width="${size}" height="${size}" aria-hidden="true">
      <circle cx="${size / 2}" cy="${size / 2}" r="${r}" fill="none" stroke="var(--track)" stroke-width="12"/>
      <circle cx="${size / 2}" cy="${size / 2}" r="${r}" fill="none" stroke="var(--accent)" stroke-width="12" stroke-linecap="round"
        stroke-dasharray="${on} ${c}" transform="rotate(-90 ${size / 2} ${size / 2})"/></svg>
      <div class="mid"><span style="font:700 34px var(--display)">${Math.round(pct)}%</span><span class="muted">${esc(label)}</span></div></div>`;
  };
  const editBox = (key, value, attrs = '') =>
    `<input class="field small" data-key="${key}" value="${esc(value)}" ${attrs}>`;

  // ---- reading -------------------------------------------------------------------------------

  const plural = (n, one, many) => `${n} ${n === 1 ? one : many}`;
  const hueOf = (x) => clamp(Math.round(Number(x.hue) || 0), 0, 359);

  /** A cover drawn from the title, author and a colour of the book's own. */
  const cover = (x, size = '') => `<div class="bookcover ${size}" style="--h:${hueOf(x)}" aria-hidden="true">
      <span class="ct">${esc(x.title)}</span>${x.author ? `<span class="ca">${esc(x.author)}</span>` : ''}</div>`;

  function bookNow(b, r, large) {
    const progress = b.totalPages
      ? `<div class="rd-prog"><span>Page <b>${b.currentPage}</b> of ${b.totalPages}</span><span><b>${b.percent}%</b></span></div>
         <div class="bar"><span style="width:${clamp(b.percent, 0, 100)}%"></span></div>`
      : `<div class="rd-prog"><span>Page <b>${b.currentPage}</b></span>
           <button class="linkish" data-act="edit" data-v="book-edit">Add the page count</button></div>
         <div class="bar"><span style="width:0"></span></div>`;

    let pace = '';
    if (b.atEnd) pace = '<span>You’ve reached the last page.</span>';
    else if (b.finishBy && b.overdue) pace = `<span class="warn">The finish-by date, ${esc(b.finishByText)}, has passed · ${plural(b.pagesLeft, 'page', 'pages')} left</span>`;
    else if (b.finishBy && b.pagesADay) {
      const isGoal = r.goalBy === 'pages' && r.goalPages === b.pagesADay;
      pace = `<span><b>${plural(b.pagesADay, 'page', 'pages')} a day</b> to finish by ${esc(b.finishByText)}</span>
        ${isGoal ? '' : `<button class="linkish" data-act="rgoal.use" data-v="${b.pagesADay}">Use as daily goal</button>`}`;
    } else if (b.totalPages) pace = `<span>${plural(b.pagesLeft, 'page', 'pages')} left${b.daysLeft ? ` · about ${plural(b.daysLeft, 'day', 'days')} at your pace` : ''}</span>`;

    const actions = b.atEnd
      ? `<button class="btn primary" data-act="book.finish" data-id="${esc(b.id)}">Mark as finished</button>`
      : `<button class="btn" data-act="read" data-min="0" data-pages="5" data-id="${esc(b.id)}">+5 pages</button>
         <label class="onpage">On page ${editBox('book-page', '', `type="number" min="0" ${b.totalPages ? `max="${b.totalPages}"` : ''} placeholder="${b.currentPage}"
           data-enter="book.page" data-id="${esc(b.id)}" aria-label="The page you’re on now; press Enter"`)}</label>`;

    const edit = `<button class="btn small icon" data-act="edit" data-v="book-edit" aria-label="Edit ${esc(b.title)}" title="Edit book">${ICON.pen}</button>`;
    const done = r.finished.length ? `<span>${plural(r.finished.length, 'book', 'books')} finished this year</span>` : '';
    // Slide the new book in from the side its arrow points to, once, when the switch comes back.
    const slide = S.slide && S.slideFrom !== b.id ? ` slide-${S.slide}` : '';
    if (slide) { S.slide = null; S.slideFrom = null; }
    return `<div class="rd-book${slide}">${cover(b)}
      <div class="rd-info">${head('book', 'Reading now', done)}
        <div class="rd-titlerow"><div class="rd-title" title="${esc(b.title)}">${esc(b.title)}</div>${edit}</div>
        ${b.author ? `<div class="rd-author">by ${esc(b.author)}</div>` : ''}
        ${progress}
        ${pace ? `<div class="rd-pace">${pace}</div>` : ''}
        <div class="rd-actions">${actions}</div>
        ${bookSwitch(r, large)}</div></div>`;
  }

  /** ‹ › step through the books being read, in the order they were added, and + adds one. */
  function bookSwitch(r, large) {
    const step = (x, dir, glyph) => x
      ? `<button class="round sm" data-act="book.pick" data-id="${esc(x.id)}" data-dir="${dir}"
           aria-label="${dir === 'prev' ? 'Previous' : 'Next'} book: ${esc(x.title)}" title="${esc(x.title)}${x.author ? ' by ' + esc(x.author) : ''}">${glyph}</button>`
      : '';
    const where = r.count > 1
      ? `${step(r.prev, 'prev', '‹')}<span class="rd-count"><b>${r.position}</b> of ${r.count}</span>${step(r.next, 'next', '›')}`
      : '';
    // In the large size the covers below already have a + of their own.
    const add = large ? '' : '<button class="bookchip add" data-act="edit" data-v="book-new">+ Book</button>';
    return where || add ? `<div class="rd-switch">${where}${add}</div>` : '';
  }

  function shelfCovers(r) {
    const reading = r.shelf.map((x) => `<button class="shelfbook" data-act="book.pick" data-id="${esc(x.id)}" title="Read ${esc(x.title)} now">
        ${cover(x, 'small')}<span class="badge">${x.percent}%</span></button>`).join('');
    const done = r.finished.map((x) => `<div class="shelfbook done" title="${esc(x.title)}: finished ${esc(x.finishedText)}">
        ${cover(x, 'small')}<span class="badge tick">✓</span></div>`).join('');
    return `<div class="rd-covers">
      <div class="rd-covers-row"><span class="lbl">Also reading</span><div class="covers">${reading}
        <button class="shelfbook" data-act="edit" data-v="book-new" aria-label="Add a book"><div class="bookcover small blank">+</div></button></div></div>
      ${done ? `<div class="rd-covers-row"><span class="lbl">Finished this year · ${r.finished.length}</span><div class="covers">${done}</div></div>` : ''}</div>`;
  }

  function readingToday(r) {
    const unit = r.goalBy === 'pages' ? 'pages' : 'min';
    const goal = S.editing === 'goal-reading'
      ? `<div class="rd-goal">
          <div class="seg" role="group" aria-label="Measure reading in">
            <button class="${unit === 'min' ? 'on' : ''}" data-act="rgoal.by" data-v="minutes" aria-pressed="${unit === 'min'}">Minutes</button>
            <button class="${unit === 'pages' ? 'on' : ''}" data-act="rgoal.by" data-v="pages" aria-pressed="${unit === 'pages'}">Pages</button></div>
          <div class="rd-goal-row">${editBox('goal-reading', r.goal, `type="number" min="1" max="${unit === 'pages' ? 1000 : 600}"
            data-enter="goal" data-v="${unit === 'pages' ? 'readingPages' : 'reading'}" aria-label="${unit === 'pages' ? 'Pages' : 'Minutes'} a day" style="width:72px"`)}
            <span class="muted">a day</span><button class="btn small primary" data-act="rgoal.save">Save</button></div></div>`
      : `<button class="btn small" data-act="edit" data-v="goal-reading" title="Change the goal">goal ${r.goal} ${unit} a day</button>`;
    return `<div class="rd-today">
      <span class="lbl">Today</span>
      <div class="big">${r.done}<small> / ${r.goal} ${unit}</small></div>
      <div class="bar thin"><span style="width:${r.goal ? clamp(r.done / r.goal * 100, 0, 100) : 0}%"></span></div>
      <div class="rd-also">${plural(r.pages, 'page', 'pages')} · ${r.minutes} min</div>
      <div class="rd-step"><button class="round sm ghost" data-act="read" data-min="-10" data-pages="0" aria-label="Take back 10 minutes">−</button>
        <span>10 min</span><button class="round sm" data-act="read" data-min="10" data-pages="0" aria-label="Add 10 minutes">+</button></div>
      ${goal}</div>`;
  }

  function bookForm(b) {
    const del = b && S.confirm === b.id;
    return `<section class="card reading-form">${head('book', b ? 'Edit book' : 'Add a book')}
      <div class="rd-form">
        <label class="f wide"><span>Title</span>${editBox('bk-title', b ? b.title : '', 'maxlength="120" placeholder="Deep Work" data-enter="book.save"')}</label>
        <label class="f wide"><span>Author</span>${editBox('bk-author', b ? b.author : '', 'maxlength="120" placeholder="Cal Newport" data-enter="book.save"')}</label>
        <label class="f"><span>On page</span>${editBox('bk-page', b ? b.currentPage : 0, 'type="number" min="0" data-enter="book.save"')}</label>
        <label class="f"><span>Pages in all</span>${editBox('bk-total', b && b.totalPages ? b.totalPages : '', 'type="number" min="0" placeholder="296" data-enter="book.save"')}</label>
        <label class="f"><span>Finish by <em>optional</em></span>${editBox('bk-by', b && b.finishBy ? b.finishBy : '', 'type="date" data-enter="book.save"')}</label>
      </div>
      <div class="rd-formbtns"><button class="btn primary" data-act="book.save">${b ? 'Save' : 'Add book'}</button>
        <button class="btn" data-act="cancel">Cancel</button>
        ${b ? `<span style="flex:1"></span>
          <button class="btn" data-act="book.finish" data-id="${esc(b.id)}">Mark as finished</button>
          <button class="btn${del ? ' danger' : ''}" data-act="book.delete" data-id="${esc(b.id)}">${del ? 'Click again to remove' : 'Remove'}</button>` : ''}</div>
    </section>`;
  }

  // ---- the water glass ----------------------------------------------------------------------
  // A tumbler with rounded corners. Two waves drift across the surface, bubbles rise, and the
  // level eases from where it was to where it is now (the page is redrawn, so the last level is
  // kept in S). A glass added since the last drawing pours in from above first.

  const GLASS = 'M10 6 L18 113 Q19.4 126 32 126 H64 Q76.6 126 78 113 L86 6';
  const GLASS_IN = 'M13.5 8 L21 112.5 Q22.2 122.5 32 122.5 H64 Q73.8 122.5 75 112.5 L82.5 8 Z';
  const WATER_TOP = 16, WATER_BOTTOM = 121, NO_WATER = 136;

  /** A wave 4 periods (192 units) long, filled down past the bottom; drifting 96 units loops it. */
  const wave = (phase, amp) => {
    let d = `M${-phase} 0 Q${12 - phase} ${-amp} ${24 - phase} 0`;
    for (let x = 48; x <= 192 + 48; x += 24) d += ` T${x - phase} 0`;
    return d + ` V140 H${-phase} Z`;
  };

  function glass(count, frac) {
    const level = frac > 0 ? WATER_BOTTOM - (WATER_BOTTOM - WATER_TOP) * frac : NO_WATER;
    const from = S.water ? S.water.level : NO_WATER; // fills up when the dashboard opens
    const poured = S.water && count > S.water.count;
    S.water = { level, count };
    const bubbles = frac > 0 ? [[32, 0, 2.2], [50, 1.4, 1.6], [64, 2.6, 2]].map(([x, delay, r]) =>
      `<circle class="bub" cx="${x}" cy="118" r="${r}" style="animation-delay:${delay}s;--rise:${Math.min(-6, -(118 - level - 6))}px"/>`).join('') : '';
    return `<svg class="glass${poured ? ' pouring' : ''}${frac >= 1 ? ' full' : ''}" width="96" height="134" viewBox="0 0 96 134" aria-hidden="true">
      <defs>
        <clipPath id="glass-in"><path d="${GLASS_IN}"/></clipPath>
        <linearGradient id="liq" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="var(--liquid-1)"/><stop offset="1" stop-color="var(--liquid-2)"/></linearGradient>
        <linearGradient id="glass-body" x1="0" y1="0" x2="1" y2="0">
          <stop offset="0" stop-color="#fff" stop-opacity=".16"/><stop offset=".45" stop-color="#fff" stop-opacity=".04"/><stop offset="1" stop-color="#fff" stop-opacity=".12"/></linearGradient>
      </defs>
      <ellipse class="g-shadow" cx="48" cy="130" rx="30" ry="3"/>
      <path d="${GLASS}" fill="url(#glass-body)"/>
      ${poured ? (() => {
        const len = Math.min(level, WATER_BOTTOM) + 26; // from above the rim down into the water
        return `<rect class="stream" x="44.5" y="-22" width="7" height="${len}" rx="3.5" style="--len:${len}px"/>`;
      })() : ''}
      <g clip-path="url(#glass-in)">
        <g class="wv" style="transform:translateY(${from}px)" data-to="${level}">
          <path class="wave back" d="${wave(24, 2.6)}"/>
          <path class="wave front" d="${wave(0, 3.2)}" fill="url(#liq)"/>
        </g>
        ${bubbles}
      </g>
      <path class="g-edge" d="${GLASS}"/>
      <ellipse class="g-rim" cx="48" cy="6" rx="38" ry="3.4"/>
      <path class="g-shine" d="M20.5 18 Q22.5 62 26 106"/>
      <path class="g-shine thin" d="M77 20 Q75.6 50 73.8 82"/>
    </svg>`;
  }

  // ---- widgets --------------------------------------------------------------------------------

  const W = {
    hero(s) {
      const next = s.meetings.next;
      return `<section class="card hero"><div style="min-width:0">
        <div class="date">${esc(s.monthDay)}</div>
        <div class="greet">${esc(s.greeting)}</div>
        <div class="muted" style="font-size:15px">${esc(s.longDate)}</div>
        <div class="pills">
          ${next ? `<span class="pill">Next: ${esc(next.subject)} · ${esc(next.time)}${next.where ? ' on ' + esc(next.where) : ''}</span>` : ''}
          <span class="pill plain">${s.water.today} of ${s.water.goal} glasses</span>
        </div></div>${ring(s.dayPercent, 'of the day gone', 170)}</section>`;
    },

    calendar(s) {
      const [y, m, d] = s.today.split('-').map(Number);
      const first = new Date(y, m - 1 + S.monthOffset, 1);
      const start = new Date(first);
      start.setDate(1 - (first.getDay() + 6) % 7);
      let cells = ['M', 'T', 'W', 'T', 'F', 'S', 'S'].map((w) => `<span class="wd">${w}</span>`).join('');
      for (let i = 0; i < 42; i++) {
        const c = new Date(start);
        c.setDate(start.getDate() + i);
        const today = c.getFullYear() === y && c.getMonth() === m - 1 && c.getDate() === d;
        const date = isoOf(c), open = s.day && s.day.date === date;
        cells += `<button class="d${c.getMonth() !== first.getMonth() ? ' out' : ''}${today ? ' today' : ''}${open ? ' open' : ''}"
          data-act="day" data-v="${date}" aria-label="Show ${c.toDateString()}">${c.getDate()}</button>`;
      }
      const nav = `<button class="btn small icon" data-act="month" data-v="-1" aria-label="Previous month">‹</button>
        ${S.monthOffset ? '<button class="btn small" data-act="month" data-v="0">Today</button>' : ''}
        <button class="btn small icon" data-act="month" data-v="1" aria-label="Next month">›</button>`;
      return `<section class="card">${head('cal', `${MONTHS[first.getMonth()]} ${first.getFullYear()}`, nav)}<div class="month">${cells}</div></section>`;
    },

    meetings(s) {
      const mt = s.meetings;
      const msg = {
        setup: 'Set up Google Calendar from the tray menu: Meetings.',
        signedOut: mt.message || 'Sign in to Google from the tray menu (Meetings) to see your meetings here.',
        signingIn: 'Finish signing in in your browser…',
        loading: 'Reading your calendar…',
      }[mt.state];
      let body;
      if (msg) body = `<div class="empty">${esc(msg)}</div>`;
      else if (!mt.today.length) body = `<div class="empty">No meetings today.</div>`;
      else body = mt.today.map((m) => `<div class="meet${m.past ? ' past' : ''}${m.live ? ' live' : ''}">
          <span class="time">${esc(m.time)}</span>
          <span class="what"><b title="${esc(m.subject)}">${esc(m.subject)}</b><span class="muted">${esc(m.where || (m.allDay ? '' : 'until ' + m.endTime))}</span></span>
          ${m.canJoin && !m.past ? `<button class="btn small primary" data-act="join" data-id="${esc(m.id)}">Join</button>` : ''}
        </div>`).join('');
      const foot = mt.state === 'problem' ? esc(mt.message || 'Couldn’t read the calendar.') : mt.updated ? `Google Calendar · updated ${esc(mt.updated)}` : '';
      return `<section class="card">${head('cal', 'Today’s meetings')}<div class="scroll" data-scroll="meet" style="display:flex;flex-direction:column;gap:8px">${body}</div>
        ${foot ? `<div class="muted">${foot}</div>` : ''}</section>`;
    },

    notes(s) {
      const done = s.notes.filter((n) => n.done).length;
      const items = s.notes.map((n) => `<div class="item${n.done ? ' done' : ''}">
          ${check(n.done, 'note.toggle', n.id, (n.done ? 'Not done: ' : 'Done: ') + n.text)}
          <span class="text" title="${esc(n.text)}">${esc(n.text)}</span>
          <button class="x" data-act="note.delete" data-id="${esc(n.id)}" aria-label="Delete note: ${esc(n.text)}">×</button></div>`).join('');
      return `<section class="card">${head('list', 'Notes', `${done} of ${s.notes.length}`)}
        <div class="scroll" data-scroll="notes">${items || '<div class="empty">Nothing yet. Add a note below.</div>'}</div>
        <div class="add"><input class="field" data-key="note-new" data-enter="note.add" maxlength="500" placeholder="Add a note, press Enter" aria-label="New note"></div></section>`;
    },

    water(s, w) {
      const wt = s.water, frac = wt.goal ? clamp(wt.today / wt.goal, 0, 1) : 0;
      const dots = Array.from({ length: Math.min(wt.goal, 16) }, (_, i) => `<i class="${i < wt.today ? 'on' : ''}"></i>`).join('');
      const goal = S.editing === 'goal-water'
        ? editBox('goal-water', wt.goal, 'type="number" min="1" max="30" data-enter="goal" data-v="water" aria-label="Glasses a day" style="width:64px"')
        : `<button class="btn small" data-act="edit" data-v="goal-water" title="Change the goal">goal ${wt.goal}</button>`;
      return `<section class="card">${head('drop', 'Water', goal)}
        <div class="water-body">${glass(wt.today, frac)}
          <div style="display:flex;flex-direction:column;gap:8px">
            <div class="big">${wt.today}<small>/${wt.goal}</small></div>
            <div class="dots" aria-hidden="true">${dots}</div>
            <div style="display:flex;gap:10px;margin-top:4px">
              <button class="round ghost" data-act="water" data-v="-1" aria-label="One glass less">−</button>
              <button class="round" data-act="water" data-v="1" aria-label="One glass more">+</button>
            </div>
          </div>
          ${w.size !== '1x1' ? `<div class="bars" style="align-self:stretch">${bars(wt.week, Math.max(wt.goal, 1))}</div>` : ''}
        </div></section>`;
    },

    sleep(s) {
      const sl = s.sleep;
      const goal = S.editing === 'goal-sleep'
        ? editBox('goal-sleep', sl.goal, 'type="number" min="3" max="14" step="0.5" data-enter="goal" data-v="sleep" aria-label="Hours a night" style="width:64px"')
        : `<button class="btn small" data-act="edit" data-v="goal-sleep" title="Change the goal">goal ${sl.goal} h</button>`;
      return `<section class="card">${head('moon', 'Sleep', goal)}
        <div style="display:flex;align-items:center;justify-content:space-between;gap:12px">
          <div class="big">${sl.hours ?? '–'}<small> h</small></div>
          <div style="display:flex;flex-direction:column;gap:4px;font-size:12px;color:var(--faint)">
            <label style="display:flex;gap:8px;align-items:center;justify-content:flex-end">Bed <input class="field small" type="time" data-key="bed" data-change="sleep" value="${esc(sl.bed || '')}"></label>
            <label style="display:flex;gap:8px;align-items:center;justify-content:flex-end">Wake <input class="field small" type="time" data-key="wake" data-change="sleep" value="${esc(sl.wake || '')}"></label>
          </div>
        </div>
        <div class="bars">${bars(sl.week, Math.max(10, sl.goal + 2))}</div></section>`;
    },

    reading(s, w) {
      const r = s.reading, b = r.book, large = w.size === '2x2';
      if (S.editing === 'book-new' || (S.editing === 'book-edit' && b)) return bookForm(S.editing === 'book-edit' ? b : null);
      const main = b ? bookNow(b, r, large) : `<div class="rd-book">
          <button class="bookcover blank" data-act="edit" data-v="book-new" aria-label="Add a book">+</button>
          <div class="rd-info">${head('book', 'Reading')}
            <div class="rd-title">What are you reading?</div>
            <div class="rd-pace">Add a book to see how far you are and when you’ll finish it.</div>
            <div class="rd-actions"><button class="btn primary" data-act="edit" data-v="book-new">Add a book</button></div></div></div>`;
      return `<section class="card reading${large ? ' large' : ''}">
        <div class="rd-left">${main}${large ? shelfCovers(r) : ''}</div>
        <div class="rd-divider" aria-hidden="true"></div>${readingToday(r)}</section>`;
    },

    habits(s) {
      const items = s.habits.map((h) => {
        if (S.editing === 'habit-' + h.id) {
          return `<div class="habit"><div class="line">
            ${editBox('habit-name', h.name, `maxlength="60" aria-label="Habit name" data-enter="habit.save" data-id="${esc(h.id)}" style="flex:1"`)}
            <input class="field small" type="time" data-key="habit-at" value="${esc(h.at || '')}" aria-label="Time on the week calendar" title="Show on the week calendar at">
          </div><div class="line">
            <button class="btn small primary" data-act="habit.save" data-id="${esc(h.id)}">Save</button>
            <button class="btn small" data-act="cancel">Cancel</button>
            <button class="btn small" data-act="habit.delete" data-id="${esc(h.id)}" style="margin-left:auto">Delete</button>
          </div></div>`;
        }
        return `<div class="habit"><div class="line">
            ${check(h.done, 'habit.toggle', h.id, (h.done ? 'Not done: ' : 'Done: ') + h.name)}
            <span class="name" title="${esc(h.name)}">${esc(h.name)}${h.at ? ` <span class="muted">· ${esc(h.at)}</span>` : ''}</span>
            <span class="tools"><button class="shelfbook" data-act="edit" data-v="habit-${esc(h.id)}" aria-label="Edit ${esc(h.name)}">✎</button></span>
            <span class="streak" title="Days in a row">${h.streak}</span></div>
          <div class="thin"><span style="width:${clamp(h.streak / 30, 0, 1) * 100}%"></span></div></div>`;
      }).join('');
      return `<section class="card">${head('loop', 'Habits', 'streak')}
        <div class="scroll" data-scroll="habits" style="display:flex;flex-direction:column;gap:8px">${items || '<div class="empty">No habits yet.</div>'}</div>
        <div class="add"><input class="field" data-key="habit-new" data-enter="habit.add" maxlength="60" placeholder="Add a habit" aria-label="New habit"></div></section>`;
    },

    weekcal(s) {
      const wk = s.week;
      const blocks = wk.days.flatMap((d) => d.blocks);
      const h0 = clamp(Math.min(7, ...blocks.map((b) => Math.floor(b.start))), 0, 23);
      const h1 = clamp(Math.max(22, ...blocks.map((b) => Math.ceil(b.end))), h0 + 1, 24);
      const span = h1 - h0, pct = (h) => ((h - h0) / span) * 100;
      const hours = [];
      for (let h = h0; h < h1; h++) hours.push(`<span style="top:${pct(h)}%">${String(h).padStart(2, '0')}:00</span>`);
      const lines = hours.map((_, i) => `<i class="wk-line" style="top:${pct(h0 + i)}%"></i>`).join('');
      const why = wk.meetingsKnown ? '' : {
        setup: 'Set up Google Calendar to see meetings here.', signedOut: 'Sign in to Google to see meetings here.',
      }[s.meetings.state] || 'Reading this week’s meetings…';
      const cols = wk.days.map((d) => `<div class="wk-col${d.isToday ? ' today' : ''}">${lines}
          ${d.blocks.map((b) => `<div class="blk ${b.kind}${b.end - b.start < 1.3 ? ' short' : ''}" style="top:${pct(b.start)}%;height:max(24px, ${pct(b.end) - pct(b.start)}%);left:${(b.column / b.columns) * 100}%;width:${100 / b.columns}%">
            <div ${b.meetingId ? `data-act="join" data-id="${esc(b.meetingId)}" role="button" tabindex="0" title="Open ${esc(b.title)}"` : ''}><b>${esc(b.title)}</b><small>${esc(b.time)}</small></div></div>`).join('')}
          ${d.isToday && wk.nowHour >= h0 && wk.nowHour <= h1 ? `<div class="now" style="top:${pct(wk.nowHour)}%"></div>` : ''}</div>`).join('');
      const nav = `<button class="btn small icon" data-act="week" data-v="-1" aria-label="Previous week">‹</button>
        <button class="btn small" data-act="week" data-v="0">This week</button>
        <button class="btn small icon" data-act="week" data-v="1" aria-label="Next week">›</button>`;
      return `<section class="card">
        <div class="head"><span style="font:600 22px var(--display)">${esc(wk.title)}</span>
          <span class="muted">${why ? esc(why) : 'Bright: Google Calendar · plain: habits with a time'}</span><div class="right">${nav}</div></div>
        <div class="wk">
          <div class="wk-row"><span></span>${wk.days.map((d) => `<div class="wk-day${d.isToday ? ' today' : ''}"><div class="n">${esc(d.name)}</div><div class="d">${d.number}</div></div>`).join('')}</div>
          <div class="wk-row"><span class="muted" style="font-size:11px;align-self:center">all day</span>${wk.days.map((d) => `<div class="allday">${d.allDay.map((a) => `<span title="${esc(a)}">${esc(a)}</span>`).join('')}</div>`).join('')}</div>
          <div class="wk-row wk-body" style="flex:1;min-height:0;grid-template-rows:1fr"><div class="wk-hours">${hours.join('')}</div>${cols}</div>
        </div></section>`;
    },

    weeknums(s) {
      return `<section class="card">${head('chart', 'The week in numbers')}<div class="stats">${s.week.numbers.map((n) => `<div class="stat">
          <div class="v">${esc(n.value)} <small>${esc(n.unit)}</small></div><div>${esc(n.label)}</div>
          <div class="t ${n.tone}">${esc(n.trend || ' ')}</div></div>`).join('')}</div></section>`;
    },

    areas(s) {
      const rows = s.year.areas.map((a, i) => {
        const name = S.editing === 'area-' + i
          ? editBox('area-name', a.name, `maxlength="24" style="width:90px" aria-label="Area name" data-enter="area.rename" data-i="${i}"`)
          : `<span class="name" data-dbl="area-${i}" title="Double-click to rename">${esc(a.name)}</span>`;
        const segs = Array.from({ length: 10 }, (_, k) => `<button class="${k < a.score ? 'on' : ''}${k === a.score - 1 ? ' top' : ''}${k === a.last - 1 ? ' last' : ''}"
            data-act="area" data-i="${i}" data-v="${a.score === k + 1 ? k : k + 1}" aria-label="${esc(a.name)}: ${k + 1}"><i></i></button>`).join('');
        return `<div class="area"><span class="score">${a.score}</span>${name}<div class="segs">${segs}</div><span class="was">last wk ${a.last}</span></div>`;
      }).join('');
      return `<section class="card">${head('star', 'Life areas · this week', 'Click a bar to score 0–10')}<div class="scroll" data-scroll="areas">${rows}</div></section>`;
    },

    radar(s) {
      const areas = s.year.areas, n = areas.length, c = 220, R = 150;
      const pt = (i, v) => { const a = -Math.PI / 2 + i * 2 * Math.PI / n; return [c + Math.cos(a) * R * v / 10, c + Math.sin(a) * R * v / 10]; };
      const poly = (vals) => vals.map((v, i) => pt(i, v).map((x) => x.toFixed(1)).join(',')).join(' ');
      let svg = [2, 4, 6, 8, 10].map((v) => `<polygon points="${poly(areas.map(() => v))}" fill="none" stroke="var(--card-border)"/>`).join('');
      svg += areas.map((a, i) => {
        const [x, y] = pt(i, 10), [lx, ly] = pt(i, 11.6);
        const anchor = Math.abs(lx - c) < 5 ? 'middle' : lx > c ? 'start' : 'end';
        return `<line x1="${c}" y1="${c}" x2="${x}" y2="${y}" stroke="var(--card-border)"/>
          <text x="${lx}" y="${ly}" fill="var(--ink)" font-size="13" text-anchor="${anchor}" dominant-baseline="middle">${esc(a.name)}</text>`;
      }).join('');
      svg += `<polygon points="${poly(areas.map((a) => a.last))}" fill="none" stroke="var(--faint2)" stroke-width="1.5" stroke-dasharray="5 4"/>`;
      svg += `<polygon points="${poly(areas.map((a) => a.score))}" fill="var(--accent)" fill-opacity=".32" stroke="var(--accent)" stroke-width="2" stroke-linejoin="round"/>`;
      svg += areas.map((a, i) => { const [x, y] = pt(i, a.score); return `<circle cx="${x}" cy="${y}" r="4.5" fill="var(--accent)"/>`; }).join('');
      return `<section class="card">${head('star', 'Balance', '<span>solid: this week · dashed: last week</span>')}
        <div class="radar"><svg viewBox="-40 0 520 440" role="img" aria-label="This week's life-area scores against last week's">${svg}</svg></div></section>`;
    },

    heatmap(s) {
      const yr = s.year, first = new Date(yr.year, 0, 1);
      const lead = (first.getDay() + 6) % 7;
      const cells = [];
      const days = [...Array(lead).fill(null), ...yr.heat];
      for (let col = 0; col * 7 < days.length; col++) {
        const week = days.slice(col * 7, col * 7 + 7);
        const firstOfMonth = week.find((d) => d && d.date.endsWith('-01'));
        cells.push(`<span class="m">${firstOfMonth ? MONTHS[Number(firstOfMonth.date.slice(5, 7)) - 1].slice(0, 3) : ''}</span>`);
        for (let r = 0; r < 7; r++) {
          const d = week[r];
          const cls = !d ? 'hx' : d.shade < 0 ? 'hf' : 'h' + d.shade;
          cells.push(`<i class="${cls}${d && d.date === s.today ? ' htoday' : ''}"${d ? ` title="${esc(d.date)}" data-act="day" data-v="${esc(d.date)}"` : ''}></i>`);
        }
      }
      const legend = `<span class="legend">Less <i class="h0"></i><i class="h1"></i><i class="h2"></i><i class="h3"></i><i class="h4"></i> More</span>`;
      return `<section class="card">${head('grid', `${yr.year} · goals met`, `${yr.allGoalDays} days hit every goal · best streak ${yr.bestStreak} · ${legend}`)}
        <div class="heat"><div class="days"><span></span><span>Mon</span><span></span><span>Wed</span><span></span><span>Fri</span><span></span><span>Sun</span></div>
        <div class="cells">${cells.join('')}</div></div></section>`;
    },
  };

  // ---- one day, opened from the calendar or the heatmap ----------------------------------------

  const isoOf = (c) => `${c.getFullYear()}-${String(c.getMonth() + 1).padStart(2, '0')}-${String(c.getDate()).padStart(2, '0')}`;

  function daySheet(d, entering) {
    if (!d) return '';
    const hours = (h) => (Math.round(h * 10) / 10).toString();
    const meter = (value, goal) => `<div class="bar thin"><span style="width:${goal > 0 ? clamp(value / goal, 0, 1) * 100 : 0}%"></span></div>`;
    const tile = (icon, title, body, wide = '') =>
      `<div class="ds-tile${wide}"><div class="ds-lbl"><span class="chip" aria-hidden="true">${ICON[icon]}</span>${esc(title)}</div>${body}</div>`;
    const none = (text) => `<div class="ds-none">${esc(text)}</div>`;

    const tiles = [];
    if (!d.isFuture) {
      const dots = Array.from({ length: Math.min(d.waterGoal, 16) }, (_, i) => `<i class="${i < d.water ? 'on' : ''}"></i>`).join('');
      tiles.push(tile('drop', 'Water', `<div class="ds-big">${d.water}<small>/${d.waterGoal} glasses</small></div><div class="ds-dots">${dots}</div>`));

      tiles.push(tile('moon', 'Sleep', d.sleepHours != null
        ? `<div class="ds-big">${hours(d.sleepHours)}<small> h</small></div>${meter(d.sleepHours, d.sleepGoal)}
           <div class="ds-sub">${esc(d.bed || '–')} → ${esc(d.wake || '–')} · goal ${hours(d.sleepGoal)} h</div>`
        : none('Not logged')));

      const done = d.readingGoalBy === 'pages' ? d.readingPages : d.readingMinutes;
      const unit = d.readingGoalBy === 'pages' ? 'pages' : 'min';
      const books = d.books.map((b) => `<div class="ds-book"><i style="--h:${hueOf(b)}"></i><span>${esc(b.title)}</span>
          <b>${b.pages ? plural(b.pages, 'page', 'pages') : ''}${b.pages && b.minutes ? ' · ' : ''}${b.minutes ? b.minutes + ' min' : ''}</b></div>`).join('');
      tiles.push(tile('book', 'Reading', done || d.readingMinutes || d.readingPages
        ? `<div class="ds-big">${done}<small> / ${d.readingGoal} ${unit}</small></div>${meter(done, d.readingGoal)}
           <div class="ds-sub">${d.readingMinutes} min · ${plural(d.readingPages, 'page', 'pages')}</div>${books}`
        : none('No reading logged')));

      const ticked = d.habits.filter((h) => h.done).length;
      tiles.push(tile('loop', `Habits · ${ticked} of ${d.habits.length}`, d.habits.length
        ? `<ul class="ds-list">${d.habits.map((h) => `<li class="${h.done ? 'done' : ''}"><span class="ds-tick">${h.done ? ICON.tick : ''}</span>${esc(h.name)}</li>`).join('')}</ul>`
        : none('No habits yet')));
    }

    const meetings = {
      off: none('Connect Google Calendar from the tray menu (Meetings) to see meetings here.'),
      loading: none('Reading your calendar…'),
    }[d.meetingsState] ?? (d.meetings.length
      ? `<ul class="ds-list ds-meet">${d.meetings.map((m) => `<li><b>${esc(m.time)}</b><span>${esc(m.subject)}${m.where ? `<em>${esc(m.where)}</em>` : ''}</span></li>`).join('')}</ul>`
      : none('No meetings'));
    tiles.push(tile('cal', 'Meetings', meetings, d.isFuture ? ' wide' : ''));

    if (!d.isFuture) {
      const notes = [...d.notesDone.map((t) => `<li class="done"><span class="ds-tick">${ICON.tick}</span>${esc(t)}</li>`),
        ...d.notesAdded.filter((t) => !d.notesDone.includes(t)).map((t) => `<li><span class="ds-tick add">+</span>${esc(t)}</li>`)];
      tiles.push(tile('list', 'Notes', notes.length ? `<ul class="ds-list">${notes.join('')}</ul>` : none('Nothing added or ticked off')));
    }

    const r = 34, c = 2 * Math.PI * r;
    const score = d.percent == null ? '' : `<div class="ds-score" title="${d.percent}% of the day’s goals met">
        <svg width="84" height="84" aria-hidden="true"><circle cx="42" cy="42" r="${r}" fill="none" stroke="var(--track)" stroke-width="8"/>
        <circle cx="42" cy="42" r="${r}" fill="none" stroke="var(--accent)" stroke-width="8" stroke-linecap="round"
          stroke-dasharray="${c * clamp(d.percent, 0, 100) / 100} ${c}" transform="rotate(-90 42 42)"/></svg>
        <span><b>${d.percent}%</b>goals</span></div>`;
    const step = (to, dir, glyph) => `<button class="btn small icon" data-act="day" data-v="${esc(to || '')}" data-dir="${dir}"
        ${to ? '' : 'disabled'} aria-label="${dir === 'prev' ? 'Day before' : 'Day after'}">${glyph}</button>`;

    const motion = entering ? ' enter' : S.daySlide ? ' slide-' + S.daySlide : '';
    return `<div class="ds-back${entering ? ' enter' : ''}" data-act="day.close"></div>
      <section class="ds card${motion}" role="dialog" aria-modal="true" aria-label="${esc(d.title)}">
        <header class="ds-head">
          <div class="ds-nav">${step(d.prev, 'prev', '‹')}${step(d.next, 'next', '›')}</div>
          <div class="ds-title"><h2>${esc(d.title)}</h2><span>${esc(d.when)}${d.isFuture ? ' · still to come' : ''}</span></div>
          ${score}
          <button class="btn icon" data-act="day.close" aria-label="Close" title="Close (Esc)">×</button>
        </header>
        <div class="ds-grid">${tiles.join('')}</div>
      </section>`;
  }

  function bars(week, max) {
    return week.map((d) => `<div class="col${d.isToday ? ' today' : ''}" title="${esc(d.date)}: ${d.value}"><b style="height:${clamp(d.value / max, 0, 1) * 100}%"></b><span>${esc(d.day)}</span></div>`).join('');
  }

  // ---- page -----------------------------------------------------------------------------------

  function look() {
    const l = S.snap.look, k = l.shade / 100, root = document.documentElement.style;
    document.body.dataset.theme = l.theme;
    root.setProperty('--tint', (0.04 + k * 0.62).toFixed(3));
    root.setProperty('--hi', (0.30 - k * 0.22).toFixed(3));
    root.setProperty('--blur', Math.round(18 + k * 22) + 'px');
    root.setProperty('--hue', l.hue + 'deg');
  }

  function top() {
    const s = S.snap, l = s.look;
    const tabs = ['today', 'week', 'year'].map((t) =>
      `<button class="tab" role="tab" aria-selected="${S.tab === t}" data-act="tab" data-v="${t}">${cap(t)}</button>`).join('');
    let tools;
    if (S.edit) {
      const hidden = s.widgets.filter((w) => w.tab === S.tab && !w.visible);
      tools = `<div class="panel"><span class="lbl">Hidden</span>${hidden.map((w) =>
        `<button class="btn small" data-act="show" data-id="${w.id}">+ ${esc(w.label)}</button>`).join('') || '<span class="muted">none: − hides a widget</span>'}</div>`;
    } else {
      const glass = l.theme === 'glass';
      tools = `<div class="panel"><select class="theme" data-change="theme" aria-label="Theme">${l.themes.map((t) =>
        `<option value="${t}"${t === l.theme ? ' selected' : ''}>${cap(t)}</option>`).join('')}</select>
        ${glass ? `<span class="sep"></span><label>SHADE <input type="range" min="0" max="100" value="${l.shade}" data-slider="shade" aria-label="Glass shade, clear to dark"></label>
        <label>COLOUR <input type="range" min="0" max="359" value="${l.hue}" data-slider="hue" aria-label="Background colour"></label>` : ''}</div>`;
    }
    return `<div class="brand"><span class="dot"></span><span class="lbl">Chaathan’s planner</span>
        ${S.edit ? '<span class="hint">Drag to rearrange · − to hide · size to resize</span>' : ''}</div>
      <nav class="tabs" role="tablist" aria-label="Pages">${tabs}</nav>
      <div class="tools">${tools}
        <button class="btn${S.edit ? ' primary' : ''}" data-act="editmode">${S.edit ? 'Done' : 'Edit widgets'}</button>
        <span class="clock">${esc(s.clock)}</span>
        <div class="winbtns">
          ${S.win.screens > 1 ? `<button class="btn icon" data-act="win" data-v="screen" aria-label="Move to the next screen" title="Next screen">${ICON.screen}</button>` : ''}
          <button class="btn icon" data-act="win" data-v="min" aria-label="Minimise" title="Minimise">${ICON.min}</button>
          <button class="btn icon" data-act="win" data-v="toggle" aria-label="${S.win.floating ? 'Full screen' : 'Float in a window'}"
            title="${S.win.floating ? 'Full screen (or double-click the bar)' : 'Float in a window (or drag the bar)'}">${S.win.floating ? ICON.full : ICON.float}</button>
          <button class="btn icon" data-act="close" aria-label="Close dashboard" title="Close (Esc)">×</button></div></div>`;
  }

  function grid() {
    const list = S.snap.widgets.filter((w) => w.tab === S.tab && w.visible).sort((a, b) => a.order - b.order);
    if (!list.length) return `<div class="slot" style="grid-column:span 4"><section class="card"><div class="empty">Every widget on this page is hidden. Choose Edit widgets, then + to bring one back.</div></section></div>`;
    return list.map((w) => {
      const [c, r] = w.size.split('x').map(Number);
      const edit = S.edit ? `<div class="cover"></div><span class="tag">${esc(w.label)}</span>
        <button class="minus" data-act="hide" data-id="${w.id}" aria-label="Hide ${esc(w.label)}">−</button>
        <div class="edits"><button data-act="move" data-id="${w.id}" data-v="-1" aria-label="Move ${esc(w.label)} earlier">‹</button>
          <button data-act="move" data-id="${w.id}" data-v="1" aria-label="Move ${esc(w.label)} later">›</button>
          ${w.sizes.length > 1 ? `<button data-act="size" data-id="${w.id}" aria-label="Resize ${esc(w.label)}">${ICON.resize}${SIZE_NAMES[w.size] || ''} ${w.size.replace('x', '×')}</button>` : ''}</div>` : '';
      let body;
      try { body = W[w.id](S.snap, w); } catch (e) { body = `<section class="card"><div class="empty">This widget couldn’t be shown.</div></section>`; }
      return `<div class="slot" data-id="${w.id}" draggable="${S.edit}" style="grid-column:span ${c};grid-row:span ${r}">${body}${edit}</div>`;
    }).join('');
  }

  function render() {
    if (!S.snap) return;
    // Keep what you were typing and where lists were scrolled across a redraw.
    const a = document.activeElement, key = a && a.dataset ? a.dataset.key : null;
    const typing = key ? { key, value: a.value, start: a.selectionStart, end: a.selectionEnd } : null;
    // Every field changed by hand, not only the one with the cursor (forms have several).
    const kept = {};
    document.querySelectorAll('input[data-key]').forEach((f) => { if (f.value !== f.defaultValue) kept[f.dataset.key] = f.value; });
    const scrolls = {};
    document.querySelectorAll('[data-scroll]').forEach((el) => { scrolls[el.dataset.scroll] = el.scrollTop; });
    const gridTop = $('grid').scrollTop;

    look();
    document.body.classList.toggle('editing', S.edit);
    $('top').innerHTML = top();
    $('grid').innerHTML = grid();
    const hadDay = !!$('day').firstChild;
    $('day').innerHTML = daySheet(S.snap.day, !hadDay); // it comes in once, not on every redraw
    document.body.classList.toggle('day-open', !!S.snap.day);
    if (S.snap.day && !hadDay) { const x = $('day').querySelector('[data-act="day.close"].btn'); if (x) x.focus(); }
    S.daySlide = null;
    // The water starts where it was and eases to its new level.
    document.querySelectorAll('.wv[data-to]').forEach((g) => {
      void g.getBoundingClientRect(); // commit the starting level first, so the change transitions
      g.style.transform = `translateY(${g.dataset.to}px)`;
    });

    $('grid').scrollTop = gridTop;
    document.querySelectorAll('[data-scroll]').forEach((el) => { el.scrollTop = scrolls[el.dataset.scroll] || 0; });
    Object.entries(kept).forEach(([k, v]) => {
      const f = k !== S.clearKey && document.querySelector(`input[data-key="${k}"]`);
      if (f) f.value = v;
    });
    const focusKey = S.focus || (typing && typing.key);
    const el = focusKey && document.querySelector(`[data-key="${focusKey}"]`);
    if (el) {
      if (typing && typing.key === focusKey && S.clearKey !== focusKey) {
        el.value = typing.value;
        try { el.setSelectionRange(typing.start, typing.end); } catch { /* not a text field */ }
      }
      el.focus();
    }
    S.focus = null;
    S.clearKey = null;
  }

  // ---- layout changes -------------------------------------------------------------------------

  function setLayout(list) {
    list.sort((a, b) => a.order - b.order).forEach((w, i) => { w.order = i; });
    S.snap.widgets = list;
    render();
    post('layout.set', { widgets: list.map(({ id, size, visible, order }) => ({ id, size, visible, order })) });
  }

  function place(id, targetId, after) {
    const list = S.snap.widgets.slice().sort((a, b) => a.order - b.order);
    const moving = list.find((w) => w.id === id);
    const rest = list.filter((w) => w.id !== id);
    const at = rest.findIndex((w) => w.id === targetId) + (after ? 1 : 0);
    rest.splice(at, 0, moving);
    rest.forEach((w, i) => { w.order = i; });
    setLayout(rest);
  }

  function move(id, dir) {
    const visible = S.snap.widgets.filter((w) => w.tab === S.tab && w.visible).sort((a, b) => a.order - b.order);
    const i = visible.findIndex((w) => w.id === id), j = i + dir;
    if (i < 0 || j < 0 || j >= visible.length) return;
    place(id, visible[j].id, dir > 0);
  }

  // ---- input ----------------------------------------------------------------------------------

  const val = (key) => { const el = document.querySelector(`[data-key="${key}"]`); return el ? el.value : ''; };

  const ACT = {
    tab: (d) => { S.tab = d.v; S.editing = null; render(); if (S.tab === 'week') post('week.show', { offset: S.weekOffset }); },
    close: () => post('close'),
    day: (d) => { if (!d.v) return; S.daySlide = d.dir || null; post('day.show', { date: d.v }); },
    'day.close': () => { S.snap.day = null; render(); post('day.show', { date: '' }); },
    win: (d) => post('window', { action: d.v }),
    editmode: () => { S.edit = !S.edit; S.editing = null; render(); },
    month: (d) => { S.monthOffset = d.v === '0' ? 0 : S.monthOffset + Number(d.v); render(); },
    week: (d) => { S.weekOffset = d.v === '0' ? 0 : S.weekOffset + Number(d.v); post('week.show', { offset: S.weekOffset }); },
    join: (d) => post('meeting.join', { id: d.id }),
    water: (d) => post('water.add', { delta: Number(d.v) }),
    read: (d) => post('reading.add', { minutes: Number(d.min), pages: Number(d.pages), id: d.id }),
    'book.pick': (d) => {
      S.slide = d.dir || null;
      S.slideFrom = S.snap?.reading?.book?.id ?? null;
      post('book.pick', { id: d.id });
    },
    'book.finish': (d) => { S.editing = null; post('book.finish', { id: d.id }); render(); },
    'book.delete': (d) => {
      if (S.confirm !== d.id) { S.confirm = d.id; render(); return; } // asks once more: the book and its progress go
      S.confirm = null; S.editing = null;
      post('book.delete', { id: d.id });
      render();
    },
    'rgoal.by': (d) => post('goals.set', { readingBy: d.v }),
    'rgoal.use': (d) => post('goals.set', { readingBy: 'pages', readingPages: Number(d.v) }),
    'rgoal.save': () => {
      const v = Number(val('goal-reading'));
      if (Number.isFinite(v) && v > 0) post('goals.set', { [S.snap.reading.goalBy === 'pages' ? 'readingPages' : 'reading']: v });
      S.editing = null; render();
    },
    'note.toggle': (d) => post('note.toggle', { id: d.id }),
    'note.delete': (d) => post('note.delete', { id: d.id }),
    'habit.toggle': (d) => post('habit.toggle', { id: d.id }),
    'habit.delete': (d) => { S.editing = null; post('habit.delete', { id: d.id }); },
    'habit.save': (d) => {
      post('habit.rename', { id: d.id, name: val('habit-name') });
      post('habit.time', { id: d.id, at: val('habit-at') });
      S.editing = null; render();
    },
    'book.save': () => {
      const title = val('bk-title').trim();
      if (!title) { const f = document.querySelector('[data-key="bk-title"]'); if (f) f.focus(); return; }
      const book = S.editing === 'book-edit' && S.snap.reading.book;
      const details = { title, author: val('bk-author'), currentPage: Number(val('bk-page')) || 0,
        totalPages: Number(val('bk-total')) || 0, finishBy: val('bk-by') };
      post(book ? 'book.edit' : 'book.add', book ? { id: book.id, ...details } : details);
      S.editing = null; S.confirm = null; render();
    },
    area: (d) => post('area.set', { index: Number(d.i), score: Number(d.v) }),
    edit: (d) => { S.editing = d.v; S.focus = { 'goal-water': 'goal-water', 'goal-sleep': 'goal-sleep', 'goal-reading': 'goal-reading', 'book-new': 'bk-title', 'book-edit': 'bk-title' }[d.v] || (d.v.startsWith('habit-') ? 'habit-name' : null); render(); },
    cancel: () => { S.editing = null; S.confirm = null; render(); },
    hide: (d) => setLayout(S.snap.widgets.map((w) => (w.id === d.id ? { ...w, visible: false } : w))),
    show: (d) => setLayout(S.snap.widgets.map((w) => (w.id === d.id ? { ...w, visible: true } : w))),
    move: (d) => move(d.id, Number(d.v)),
    size: (d) => setLayout(S.snap.widgets.map((w) => (w.id === d.id ? { ...w, size: w.sizes[(w.sizes.indexOf(w.size) + 1) % w.sizes.length] } : w))),
  };

  const ENTER = {
    'note.add': (el) => { if (el.value.trim()) { post('note.add', { text: el.value }); S.clearKey = el.dataset.key; el.value = ''; } },
    'habit.add': (el) => { if (el.value.trim()) { post('habit.add', { name: el.value }); S.clearKey = el.dataset.key; el.value = ''; } },
    'habit.save': (el) => ACT['habit.save'](el.dataset),
    'area.rename': (el) => { post('area.rename', { index: Number(el.dataset.i), name: el.value }); S.editing = null; render(); },
    'book.save': () => ACT['book.save'](),
    'book.page': (el) => {
      if (el.value.trim() === '') return;
      post('book.page', { id: el.dataset.id, page: Number(el.value) });
      S.clearKey = el.dataset.key; el.value = '';
    },
    goal: (el) => {
      const v = Number(el.value);
      if (Number.isFinite(v)) post('goals.set', { [el.dataset.v]: v });
      S.editing = null; render();
    },
  };

  document.addEventListener('click', (e) => {
    const t = e.target.closest('[data-act]');
    if (!t || !ACT[t.dataset.act]) return;
    if (S.edit && t.closest('.card') && !t.closest('.edits')) return; // widgets are still while you arrange them
    ACT[t.dataset.act](t.dataset);
  });

  document.addEventListener('dblclick', (e) => {
    const t = e.target.closest('[data-dbl]');
    if (!t || S.edit) return;
    S.editing = t.dataset.dbl;
    S.focus = t.dataset.dbl.startsWith('area-') ? 'area-name' : null;
    render();
  });

  document.addEventListener('keydown', (e) => {
    const el = e.target;
    if (e.key === 'Enter' && el.dataset && el.dataset.enter && ENTER[el.dataset.enter]) {
      e.preventDefault();
      ENTER[el.dataset.enter](el);
      return;
    }
    if ((e.key === 'Enter' || e.key === ' ') && el.dataset && el.dataset.act && el.getAttribute('role') === 'button') {
      e.preventDefault();
      ACT[el.dataset.act] && ACT[el.dataset.act](el.dataset);
      return;
    }
    if (S.snap && S.snap.day && (e.key === 'ArrowLeft' || e.key === 'ArrowRight') && !(el.matches && el.matches('input, textarea, select'))) {
      e.preventDefault();
      const to = e.key === 'ArrowLeft' ? S.snap.day.prev : S.snap.day.next;
      if (to) ACT.day({ v: to, dir: e.key === 'ArrowLeft' ? 'prev' : 'next' });
      return;
    }
    if (e.key === 'Escape') {
      e.preventDefault();
      if (S.snap && S.snap.day) ACT['day.close']();
      else if (S.editing) { S.editing = null; render(); } else if (S.edit) { S.edit = false; render(); } else post('close');
      return;
    }
    if (e.key === 'Tab' && e.ctrlKey) {
      e.preventDefault();
      const tabs = ['today', 'week', 'year'];
      ACT.tab({ v: tabs[(tabs.indexOf(S.tab) + (e.shiftKey ? 2 : 1)) % 3] });
    }
  });

  document.addEventListener('change', (e) => {
    const el = e.target, what = el.dataset && el.dataset.change;
    if (what === 'theme') post('look.set', { theme: el.value });
    else if (what === 'sleep') post('sleep.set', { bed: val('bed'), wake: val('wake') });
    else if (el.dataset && el.dataset.slider) post('look.set', { [el.dataset.slider]: Number(el.value) });
  });

  // The sliders change the glass at once; the setting is saved when you let go.
  document.addEventListener('input', (e) => {
    const el = e.target;
    if (!el.dataset || !el.dataset.slider || !S.snap) return;
    S.snap.look[el.dataset.slider] = Number(el.value);
    look();
  });

  // ---- the top bar moves the window -----------------------------------------------------------
  // Press on an empty part of the bar and move a few pixels: Windows then moves the window (and
  // pulls a full-screen one out into a floating window). Double-click switches full screen/floating.

  const onBar = (e) => e.button === 0 && e.target.closest && e.target.closest('#top') &&
    !e.target.closest('button, select, input, label, a, [data-act]');
  let press = null;
  document.addEventListener('mousedown', (e) => { press = onBar(e) ? { x: e.screenX, y: e.screenY } : null; });
  document.addEventListener('mousemove', (e) => {
    if (!press) return;
    if (!(e.buttons & 1)) { press = null; return; }
    if (Math.abs(e.screenX - press.x) + Math.abs(e.screenY - press.y) < 5) return;
    press = null;
    post('window', { action: 'drag' });
  });
  document.addEventListener('mouseup', () => { press = null; });
  document.addEventListener('dblclick', (e) => { if (onBar(e)) post('window', { action: 'toggle' }); });

  // ---- drag to rearrange ----------------------------------------------------------------------

  document.addEventListener('dragstart', (e) => {
    const slot = e.target.closest && e.target.closest('.slot');
    if (!S.edit || !slot) { e.preventDefault(); return; }
    S.dragId = slot.dataset.id;
    e.dataTransfer.effectAllowed = 'move';
    e.dataTransfer.setData('text/plain', S.dragId);
    slot.classList.add('dragging');
  });
  document.addEventListener('dragover', (e) => {
    const slot = S.edit && e.target.closest && e.target.closest('.slot');
    if (!slot) return;
    e.preventDefault();
    document.querySelectorAll('.slot.over').forEach((s) => s !== slot && s.classList.remove('over'));
    if (slot.dataset.id !== S.dragId) slot.classList.add('over');
  });
  document.addEventListener('drop', (e) => {
    const slot = S.edit && e.target.closest && e.target.closest('.slot');
    if (!slot || !S.dragId) return;
    e.preventDefault();
    const from = S.dragId, to = slot.dataset.id;
    S.dragId = null;
    if (from === to) { render(); return; }
    const order = (id) => S.snap.widgets.find((w) => w.id === id).order;
    place(from, to, order(from) < order(to));
  });
  document.addEventListener('dragend', () => {
    S.dragId = null;
    document.querySelectorAll('.slot.dragging, .slot.over').forEach((s) => s.classList.remove('dragging', 'over'));
  });

  // ---- from C# ----------------------------------------------------------------------------------

  if (!host) {
    $('loading').textContent = 'Open the dashboard from Chaathan’s tray menu.';
    return;
  }
  host.addEventListener('message', (e) => {
    const m = e.data;
    if (m && m.type === 'window') {
      S.win = { floating: !!m.floating, screens: Number(m.screens) || 1 };
      document.body.classList.toggle('floating', S.win.floating);
      if (S.snap) $('top').innerHTML = top();
      return;
    }
    if (!m || m.type !== 'snapshot' || !m.data) return;
    S.snap = m.data;
    S.weekOffset = m.data.week.offset;
    $('loading').hidden = true;
    render();
  });
  post('ready');
})();
