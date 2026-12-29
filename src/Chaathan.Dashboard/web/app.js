// Chaathan dashboard page. It holds no data of its own: C# sends a snapshot, the page draws it
// and sends back small commands ({"type":"water.add","delta":1}). Text from the data is always
// escaped; there are no inline scripts.
'use strict';
(() => {
  const host = window.chrome && window.chrome.webview;
  const S = { secOpen: {}, snap: null, tab: 'today', edit: false, monthOffset: 0, weekOffset: 0, dragId: null, editing: null, clearKey: null,
    win: { floating: false, screens: 1 } };
  const $ = (id) => document.getElementById(id);
  const post = (type, data) => host && host.postMessage(JSON.stringify({ type, ...(data || {}) }));
  const esc = (v) => String(v ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const cap = (t) => t[0].toUpperCase() + t.slice(1);
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

  const ICON = {
    sync: '<svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M20 11a8 8 0 0 0-14.3-4.9L4 8M4 4v4h4M4 13a8 8 0 0 0 14.3 4.9L20 16M20 20v-4h-4"/></svg>',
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
    grip: '<svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.6" stroke-linecap="round"><path d="M20 10 10 20M20 16l-4 4M20 4 4 20"/></svg>',
    resize: '<svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4"><path d="M14 4h6v6M10 20H4v-6M20 4l-7 7M4 20l7-7"/></svg>',
    pen: '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2"><path d="M4 20h4L19 9a2.8 2.8 0 0 0-4-4L4 16z"/></svg>',
    min: '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4"><path d="M5 12h14"/></svg>',
    float: '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2"><rect x="8" y="3" width="13" height="13" rx="2"/><path d="M16 16v3a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-9a2 2 0 0 1 2-2h3"/></svg>',
    full: '<svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2"><rect x="4" y="4" width="16" height="16" rx="2"/></svg>',
    screen: '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2"><rect x="2" y="4" width="13" height="10" rx="1.5"/><path d="M6 18h5M8.5 14v4M17 9h5M19.5 6.5 22 9l-2.5 2.5"/></svg>',
  };
  ICON.gear = '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z"/></svg>';
  const TABS = ['today', 'week', 'knowledge', 'projects', 'year'];
  // The tabs in the order dragged into; any the snapshot leaves out keep their usual place.
  const tabs = () => {
    const mine = ((S.snap && S.snap.look.tabs) || []).filter((t) => TABS.includes(t));
    return mine.concat(TABS.filter((t) => !mine.includes(t)));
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

  function knowledgeLabel(k) {
    if (!k || !k.courses.length) return 'Knowledge';
    return k.scheduled ? `Knowledge · ${k.done} of ${k.scheduled} done today` : `Knowledge · ${k.courses.length} course${k.courses.length === 1 ? '' : 's'}`;
  }

  // ---- the date card: a few designs, stepped through with ‹ › and remembered on this machine ----

  const HERO = [
    { id: 'classic', name: 'Classic' }, { id: 'quiet', name: 'Quiet' }, { id: 'next', name: 'Next up' },
    { id: 'timeline', name: 'Day timeline' }, { id: 'stats', name: 'Stat row' }, { id: 'ring', name: 'Date in the ring' }];
  const HERO_KEY = 'chaathan.hero';
  function heroAt() {
    let id = null;
    try { id = localStorage.getItem(HERO_KEY); } catch { /* storage off */ }
    return Math.max(0, HERO.findIndex((h) => h.id === id));
  }
  function heroStep(dir) {
    const id = HERO[(heroAt() + dir + HERO.length) % HERO.length].id;
    try { localStorage.setItem(HERO_KEY, id); } catch { /* storage off: it stays for this redraw only */ }
  }
  // The waking day the ring measures, 06:00 to 23:00 (see DashboardSnapshot).
  const DAY_FROM = 6, DAY_TO = 23;
  const dayPos = (hhmm) => {
    const [h, m] = String(hhmm || '').split(':').map(Number);
    return Number.isFinite(h) ? clamp((h + (m || 0) / 60 - DAY_FROM) / (DAY_TO - DAY_FROM) * 100, 0, 100) : null;
  };

  /** What every design says, worked out once: the date in parts, what's next, and a one-line summary. */
  function heroFacts(s) {
    const [y, m, d] = s.today.split('-').map(Number), date = new Date(y, m - 1, d);
    const k = s.knowledge, next = s.meetings.next;
    const left = Math.max(0, s.water.goal - s.water.today);
    const study = !k || !k.scheduled ? '' : k.done >= k.scheduled ? 'Study done for today'
      : plural(k.scheduled - k.done, 'course', 'courses') + ' to study today';
    const water = !s.water.goal ? '' : left ? plural(left, 'glass', 'glasses') + ' of water to go' : 'Water goal met';
    const meet = next ? `Next: ${next.subject} at ${next.time}` : '';
    return {
      weekday: DAY_NAME[date.getDay()], day: d, month: MONTHS[m - 1], year: y, next, k, left,
      summary: [meet, study, water].filter(Boolean).join(' · ') || 'Nothing else planned today',
      study: k && k.scheduled ? { done: k.done, of: k.scheduled } : null,
    };
  }

  const heroRing = (pct, size, inner) => {
    const r = size / 2 - 8, c = 2 * Math.PI * r, on = c * clamp(pct, 0, 100) / 100;
    return `<div class="ring" style="width:${size}px;height:${size}px"><svg width="${size}" height="${size}" aria-hidden="true">
      <circle cx="${size / 2}" cy="${size / 2}" r="${r}" fill="none" stroke="var(--track)" stroke-width="10"/>
      <circle cx="${size / 2}" cy="${size / 2}" r="${r}" fill="none" stroke="var(--accent)" stroke-width="10" stroke-linecap="round"
        stroke-dasharray="${on} ${c}" transform="rotate(-90 ${size / 2} ${size / 2})"/></svg><div class="mid">${inner}</div></div>`;
  };
  const goKnowledge = (s, text) => `<button class="pill go" data-act="tab" data-v="knowledge" aria-label="Open the Knowledge tab">${esc(text || knowledgeLabel(s.knowledge))} →</button>`;

  const HERO_VIEW = {
    classic(s, f) {
      const next = f.next;
      return `<div style="min-width:0">
        <div class="date">${esc(s.monthDay)}</div>
        <div class="greet">${esc(s.greeting)}</div>
        <div class="muted" style="font-size:15px">${esc(s.longDate)}</div>
        <div class="pills">
          ${next ? `<span class="pill">Next: ${esc(next.subject)} · ${esc(next.time)}${next.where ? ' on ' + esc(next.where) : ''}</span>` : ''}
          <span class="pill plain">${s.water.today} of ${s.water.goal} glasses</span>
          ${goKnowledge(s)}
        </div></div>${ring(s.dayPercent, 'of the day gone', 170)}`;
    },

    quiet(s, f) {
      return `<div class="hq-main">
        <div class="eyebrow">${esc(f.weekday)} · ${esc(f.month)} ${f.day}</div>
        <div class="hq-greet">${esc(s.greeting)}</div>
        <div class="hq-sum">${esc(f.summary)}</div></div>
        <div class="hq-foot"><span>06:00</span><b>${s.dayPercent}% of the day gone · ${esc(s.clock)}</b><span>23:00</span></div>
        <div class="hq-bar"><span style="width:${s.dayPercent}%"></span></div>`;
    },

    next(s, f) {
      let panel;
      if (f.next) {
        const m = f.next;
        panel = `<div class="eyebrow">Up next · ${esc(m.time)}</div><div class="hn-title" title="${esc(m.subject)}">${esc(m.subject)}</div>
          <div class="muted">${esc(m.where || (m.allDay ? 'All day' : 'until ' + m.endTime))}</div>
          ${m.canJoin && !m.past ? `<button class="btn primary" data-act="join" data-id="${esc(m.id)}">Join</button>` : goKnowledge(s, 'Open Knowledge')}`;
      } else if (f.study && f.study.done < f.study.of) {
        panel = `<div class="eyebrow">Up next · study</div><div class="hn-title">Knowledge</div>
          <div class="muted">${f.study.done} of ${f.study.of} done today</div>${goKnowledge(s, 'Start studying')}`;
      } else {
        panel = `<div class="eyebrow">All clear</div><div class="hn-title">Nothing else planned</div>
          <div class="muted">${f.left ? plural(f.left, 'glass', 'glasses') + ' of water to go' : 'Water goal met'}</div>
          ${f.left ? '<button class="btn primary" data-act="water" data-v="1">+ A glass of water</button>' : ''}`;
      }
      return `<div class="hn-date"><span class="muted">${esc(f.weekday)}</span><div class="hn-day">${f.day}</div>
          <span class="muted">${esc(f.month)} ${f.year}</span><div class="hn-greet">${esc(s.greeting)}</div></div>
        <div class="hn-panel">${panel}</div>`;
    },

    timeline(s, f) {
      const blocks = s.meetings.today.filter((m) => !m.allDay).map((m) => {
        const a = dayPos(m.time), b = dayPos(m.endTime);
        return a == null ? '' : `<i class="ht-block${m.past ? ' past' : ''}" style="left:${a}%;width:${Math.max(1.2, (b ?? a) - a)}%" title="${esc(m.time)} ${esc(m.subject)}"></i>`;
      });
      const k = f.k;
      if (k) (k.sessions || []).forEach((x) => {
        const a = dayPos(x.time), c = k.courses.find((y) => y.id === x.courseId);
        if (a == null || !c) return;
        blocks.push(`<i class="ht-block study${x.status === 'done' ? ' past' : ''}" style="left:${a}%;width:${Math.max(1.2, c.minutes / 60 / (DAY_TO - DAY_FROM) * 100)}%;--c:${esc(c.color)}" title="${esc(x.time)} ${esc(c.shortName)}"></i>`);
      });
      const ticks = [6, 10, 14, 18, 23].map((h) => `<span style="left:${dayPos(h + ':00')}%">${h}</span>`).join('');
      return `<div class="ht-head"><div class="hq-greet">${esc(s.greeting)}</div><span class="muted">${esc(f.weekday.slice(0, 3))}, ${esc(f.month.slice(0, 3))} ${f.day}</span></div>
        <div class="ht-line"><div class="ht-track"><span style="width:${s.dayPercent}%"></span></div>${blocks.join('')}
          <div class="ht-now" style="left:${s.dayPercent}%"><b>Now ${esc(s.clock)}</b><i></i></div></div>
        <div class="ht-ticks">${ticks}</div>
        <div class="hq-sum">${esc(f.summary)}</div>`;
    },

    stats(s, f) {
      const st = f.study;
      return `<div><div class="muted">${esc(f.weekday)}, ${esc(f.month)} ${f.day}</div><div class="hq-greet">${esc(s.greeting)}</div></div>
        <div class="hs-row">
          <div class="hs"><span class="eyebrow">Day</span><b>${s.dayPercent}%</b><span class="muted">gone · ${esc(s.clock)}</span></div>
          <button class="hs" data-act="water" data-v="1" aria-label="Add a glass of water"><span class="eyebrow">Water</span><b>${s.water.today}<small> / ${s.water.goal}</small></b><span class="muted">glasses · + adds one</span></button>
          <button class="hs" data-act="tab" data-v="knowledge" aria-label="Open the Knowledge tab"><span class="eyebrow">Study</span>${st ? `<b>${st.done}<small> / ${st.of}</small></b>` : '<b>—</b>'}<span class="muted">${st ? 'done today' : 'none today'} →</span></button>
        </div>`;
    },

    ring(s, f) {
      return `${heroRing(s.dayPercent, 220, `<span class="eyebrow">${esc(f.month.slice(0, 3))}</span><span class="hr-day">${f.day}</span><span class="muted">${s.dayPercent}% of the day</span>`)}
        <div class="hr-text"><div class="hq-greet">${esc(s.greeting)}</div><div class="hq-sum">${esc(f.summary)}</div>
          <button class="linkish" data-act="tab" data-v="knowledge">Open Knowledge →</button></div>`;
    },
  };

  const W = {
    hero(s) {
      const at = heroAt(), id = HERO[at].id;
      const body = HERO_VIEW[id](s, heroFacts(s));
      const sw = `<div class="hero-switch">
        <button class="round sm ghost" data-act="hero" data-v="-1" aria-label="Previous design" title="Previous design">‹</button>
        <span class="rd-count" title="${esc(HERO[at].name)}"><b>${at + 1}</b> of ${HERO.length}</span>
        <button class="round sm ghost" data-act="hero" data-v="1" aria-label="Next design: ${esc(HERO[(at + 1) % HERO.length].name)}" title="Next design">›</button></div>`;
      return `<section class="card hero hero-${id}">${body}${sw}</section>`;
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
          data-act="day" data-v="${date}" aria-label="Show ${c.toDateString()}">${c.getDate()}${s.knowledge && s.knowledge.inCalendar ? courseDots(s.knowledge, c) : ''}</button>`;
      }
      const nav = `<button class="btn small icon" data-act="month" data-v="-1" aria-label="Previous month">‹</button>
        ${S.monthOffset ? '<button class="btn small" data-act="month" data-v="0">Today</button>' : ''}
        <button class="btn small icon" data-act="month" data-v="1" aria-label="Next month">›</button>`;
      return `<section class="card">${head('cal', `${MONTHS[first.getMonth()]} ${first.getFullYear()}`, nav)}<div class="month">${cells}</div></section>`;
    },

    meetings(s) {
      const mt = s.meetings;
      const msg = {
        setup: 'Set up Google Calendar in Settings (the gear above): Meetings.',
        signedOut: mt.message || 'Sign in to Google in Settings (the gear above): Meetings, to see your meetings here.',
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
          ${n.projectId ? `<button class="pj-tag" style="${cvars({ color: n.projectColor })}" data-act="project.open" data-id="${esc(n.projectId)}" title="Open ${esc(n.projectName)}">${esc(n.projectName)}</button>` : ''}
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
          ${w.cols > 1 || w.rows > 1 ? `<div class="bars" style="align-self:stretch">${bars(wt.week, Math.max(wt.goal, 1))}</div>` : ''}
        </div></section>`;
    },

    sleep(s) {
      const sl = s.sleep;
      const goal = S.editing === 'goal-sleep'
        ? editBox('goal-sleep', sl.goal, 'type="number" min="3" max="14" step="0.5" data-enter="goal" data-v="sleep" aria-label="Hours a night" style="width:64px"')
        : `<button class="btn small" data-act="edit" data-v="goal-sleep" title="Change the goal">goal ${sl.goal} h</button>`;
      const total = S.editing === 'sleep-hours'
        ? `<div style="display:flex;align-items:center;gap:6px">${editBox('sleep-hours', sl.hours ?? '', 'type="number" min="0" max="24" step="0.25" placeholder="7.5" data-enter="sleep.hours" aria-label="Hours slept; press Enter" style="width:72px"')}
            <span class="muted">h</span><button class="btn small" data-act="cancel">Cancel</button></div>`
        : `<div class="big" role="button" tabindex="0" data-act="edit" data-v="sleep-hours" style="cursor:pointer" title="Type the hours you slept">${sl.hours ?? '–'}<small> h</small></div>`;
      return `<section class="card">${head('moon', 'Sleep', goal)}
        <div style="display:flex;align-items:center;justify-content:space-between;gap:12px">
          ${total}
          <div style="display:flex;flex-direction:column;gap:4px;font-size:12px;color:var(--faint)">
            <label style="display:flex;gap:8px;align-items:center;justify-content:flex-end">Bed <input class="field small" type="time" data-key="bed" data-change="sleep" value="${esc(sl.bed || '')}"></label>
            <label style="display:flex;gap:8px;align-items:center;justify-content:flex-end">Wake <input class="field small" type="time" data-key="wake" data-change="sleep" value="${esc(sl.wake || '')}"></label>
          </div>
        </div>
        <div class="bars">${bars(sl.week, Math.max(10, sl.goal + 2))}</div></section>`;
    },

    reading(s, w) {
      const r = s.reading, b = r.book, large = w.rows > 1 && w.cols > 1;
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

    // Each habit shows its last seven days: tap a day to tick it or untick it, so a missed tick can
    // be fixed. Days it doesn't run on are greyed out and don't break the streak.
    habits(s) {
      const items = s.habits.map((h) => {
        if (S.editing === 'habit-' + h.id) {
          const draft = S.habitDays || h.days;
          const pills = DAYS_M.map((d) => {
            const on = draft.includes(d);
            return `<button class="kn-pill hb-pill${on ? ' on' : ''}" aria-pressed="${on}" data-act="habit.dayset" data-v="${d}" aria-label="${DAY_NAME[d]}">${DAY_LETTER[d]}</button>`;
          }).join('');
          return `<div class="habit"><div class="line">
            ${editBox('habit-name', h.name, `maxlength="60" aria-label="Habit name" data-enter="habit.save" data-id="${esc(h.id)}" style="flex:1"`)}
            <input class="field small" type="time" data-key="habit-at" value="${esc(h.at || '')}" aria-label="Time on the week calendar" title="Show on the week calendar at">
          </div>
          <div class="hb-days"><span class="muted">Runs on</span>${pills}</div>
          <div class="line">
            <button class="btn small primary" data-act="habit.save" data-id="${esc(h.id)}">Save</button>
            <button class="btn small" data-act="cancel">Cancel</button>
            <button class="btn small" data-act="habit.delete" data-id="${esc(h.id)}" style="margin-left:auto">Delete</button>
          </div></div>`;
        }
        const days = h.week.map((d) => {
          const when = `${DAY_NAME[new Date(d.date + 'T12:00').getDay()]}${d.isToday ? ' (today)' : ''}`;
          if (!d.due) return `<span class="hb-day off${d.isToday ? ' today' : ''}" title="${esc(when)}: day off">${esc(d.day)}</span>`;
          return `<button class="hb-day${d.done ? ' done' : ''}${d.isToday ? ' today' : ''}" data-act="habit.toggle" data-id="${esc(h.id)}" data-v="${esc(d.date)}"
            aria-pressed="${d.done}" aria-label="${esc(h.name)}, ${esc(when)}: ${d.done ? 'done' : 'not done'}" title="${esc(when)}: ${d.done ? 'done' : 'not done'}">${esc(d.day)}</button>`;
        }).join('');
        const streak = h.streak > 0 ? `<span class="streak" title="Days in a row it was done, not counting its days off">${h.streak}-day streak</span>` : '';
        const lead = h.due ? check(h.done, 'habit.toggle', h.id, (h.done ? 'Not done: ' : 'Done: ') + h.name)
          : '<span class="hb-offtoday" title="Not one of its days">off</span>';
        return `<div class="habit${h.due ? '' : ' resting'}"><div class="line">
            ${lead}
            <span class="name" title="${esc(h.name)}">${esc(h.name)}${h.at ? ` <span class="muted">· ${esc(h.at)}</span>` : ''}</span>
            <span class="tools"><button class="shelfbook" data-act="edit" data-v="habit-${esc(h.id)}" aria-label="Edit ${esc(h.name)}">✎</button></span>
            ${streak}</div>
          <div class="hb-week">${days}<span class="hb-count" title="Done on ${h.weekDone} of the ${h.weekDue} days it ran in the last 7 days">${h.weekDone}/${h.weekDue}</span></div></div>`;
      }).join('');
      const due = s.habits.filter((h) => h.due), done = due.filter((h) => h.done).length;
      const summary = due.length ? `<span title="Habits done today, of those that run today. They make up a quarter of the day's score.">today ${done}/${due.length}</span>` : '';
      return `<section class="card">${head('loop', 'Habits', summary)}
        <div class="scroll" data-scroll="habits" style="display:flex;flex-direction:column;gap:8px">${items || '<div class="empty">No habits yet.</div>'}</div>
        <div class="add"><input class="field" data-key="habit-new" data-enter="habit.add" maxlength="60" placeholder="Add a habit" aria-label="New habit"></div></section>`;
    },

    weekcal(s) {
      const wk = s.week;
      const blocks = wk.days.flatMap((d) => d.blocks);
      const work = wk.days.filter((d) => d.workFrom != null);
      const lanes = work.length && s.projects ? s.projects.lanes : [];
      const h0 = clamp(Math.min(7, ...blocks.map((b) => Math.floor(b.start)), ...work.map((d) => Math.floor(d.workFrom)), ...lanes.map((l) => Math.floor(l.from))), 0, 23);
      const h1 = clamp(Math.max(22, ...blocks.map((b) => Math.ceil(b.end)), ...work.map((d) => Math.ceil(d.workTo)), ...lanes.map((l) => Math.ceil(l.to))), h0 + 1, 24);
      const span = h1 - h0, pct = (h) => ((h - h0) / span) * 100;
      const hours = [];
      for (let h = h0; h < h1; h++) hours.push(`<span style="top:${pct(h)}%">${String(h).padStart(2, '0')}:00</span>`);
      const lines = hours.map((_, i) => `<i class="wk-line" style="top:${pct(h0 + i)}%"></i>`).join('');
      const why = wk.meetingsKnown ? '' : {
        setup: 'Set up Google Calendar to see meetings here.', signedOut: 'Sign in to Google to see meetings here.',
      }[s.meetings.state] || 'Reading this week’s meetings…';
      const opens = (b) => b.meetingId ? `data-act="join" data-id="${esc(b.meetingId)}" role="button" tabindex="0" title="Open ${esc(b.title)}"`
        : b.refId && (b.kind === 'learning' || b.kind === 'project') ? `data-act="${b.kind === 'learning' ? 'course.open' : 'project.open'}" data-id="${esc(b.refId)}" role="button" tabindex="0" title="${b.kind === 'learning' ? 'Learning' : 'Project'}: ${esc(b.title)}, ${esc(b.time)}"` : `title="${esc(b.title)}, ${esc(b.time)}"`;
      // Behind the blocks: when each project is worked on, or the plain working hours without one.
      const band = (d) => d.workFrom == null || d.workTo == null ? '' : lanes.length ? laneBands(lanes, h0, h1, true)
        : `<div class="wk-work" style="top:${pct(d.workFrom)}%;height:${pct(d.workTo) - pct(d.workFrom)}%"><b>Working hours</b></div>`;
      const cols = wk.days.map((d) => `<div class="wk-col${d.isToday ? ' today' : ''}">${lines}
          ${band(d)}
          ${d.blocks.map((b) => `<div class="blk ${b.kind}${b.end - b.start < 1.3 ? ' short' : ''}${b.columns > 1 ? ' slim' : ''}" style="top:${pct(b.start)}%;height:max(24px, ${pct(b.end) - pct(b.start)}%);left:${(b.column / b.columns) * 100}%;width:${100 / b.columns}%${b.color ? ';' + cvars(b) : ''}">
            <div ${opens(b)}><b>${esc(b.title)}</b><small>${esc(b.time)}</small></div></div>`).join('')}
          ${d.isToday && wk.nowHour >= h0 && wk.nowHour <= h1 ? `<div class="now" style="top:${pct(wk.nowHour)}%"></div>` : ''}</div>`).join('');
      const nav = `<button class="btn small icon" data-act="week" data-v="-1" aria-label="Previous week">‹</button>
        <button class="btn small" data-act="week" data-v="0">This week</button>
        <button class="btn small icon" data-act="week" data-v="1" aria-label="Next week">›</button>`;
      return `<section class="card">
        <div class="head"><span style="font:600 22px var(--display)">${esc(wk.title)}</span>
          <span class="muted">${why ? esc(why) : weekLegend(s)}</span><div class="right">${nav}</div></div>
        ${s.projects ? calShowsRadios(s.projects, true) : ''}
        <div class="wk">
          <div class="wk-row"><span></span>${wk.days.map((d) => `<div class="wk-day${d.isToday ? ' today' : ''}"><div class="n">${esc(d.name)}</div><div class="d">${d.number}</div></div>`).join('')}</div>
          <div class="wk-row"><span class="muted" style="font-size:11px;align-self:center">all day</span>${wk.days.map((d) => `<div class="allday">${d.allDay.map((a) => `<span title="${esc(a)}">${esc(a)}</span>`).join('')}</div>`).join('')}</div>
          <div class="wk-row wk-body" style="flex:1;min-height:0;grid-template-rows:1fr"><div class="wk-hours">${hours.join('')}</div>${cols}</div>
        </div></section>`;
    },

    // (weekLegend is below: what each kind of block on the week calendar is)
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

  // ---- knowledge: learning courses -------------------------------------------------------------
  // Six widgets and a detail panel. Every course carries its own colour, checked here before it
  // goes into a style.

  const DAYS_M = [1, 2, 3, 4, 5, 6, 0]; // Monday first, as the page counts days (0 = Sunday)
  const DAY_LETTER = { 1: 'M', 2: 'T', 3: 'W', 4: 'T', 5: 'F', 6: 'S', 0: 'S' };
  const DAY_NAME = { 1: 'Monday', 2: 'Tuesday', 3: 'Wednesday', 4: 'Thursday', 5: 'Friday', 6: 'Saturday', 0: 'Sunday' };
  const colorOf = (c) => (/^#[0-9a-f]{6}$/i.test(c && c.color) ? c.color : '#FF8A3D');
  const cvars = (c) => `--c:${colorOf(c)};--ct:${colorOf(c)}26;--cs:${colorOf(c)}99`;
  const courseById = (s, id) => (s.knowledge ? s.knowledge.courses.find((c) => c.id === id) : null);
  const hoursOf = (min) => (Math.round(min / 6) / 10).toString();
  const BADGE = { done: 'Done', next: 'Up next', later: 'Later', missed: 'Missed' };

  const cring = (c, size, stroke) => {
    const r = size / 2 - stroke / 2 - 1, len = 2 * Math.PI * r, on = len * clamp(c.percent, 0, 100) / 100;
    return `<div class="cring" style="${cvars(c)};width:${size}px;height:${size}px"><svg width="${size}" height="${size}" aria-hidden="true">
      <circle cx="${size / 2}" cy="${size / 2}" r="${r}" fill="none" stroke="var(--track)" stroke-width="${stroke}"/>
      <circle cx="${size / 2}" cy="${size / 2}" r="${r}" fill="none" stroke="var(--c)" stroke-width="${stroke}" stroke-linecap="round"
        stroke-dasharray="${on.toFixed(1)} ${len.toFixed(1)}" transform="rotate(-90 ${size / 2} ${size / 2})"/></svg>
      <span>${c.percent}%</span></div>`;
  };

  const spark = (c) => {
    const vals = c.week.map((d) => d.value), mx = Math.max(c.minutes, ...vals) || 1;
    const pts = vals.map((v, i) => `${(4 + i * 92 / 6).toFixed(1)},${(21 - v / mx * 18).toFixed(1)}`).join(' ');
    return `<svg class="spark" width="100" height="24" viewBox="0 0 100 24" aria-hidden="true"><polyline points="${pts}" fill="none" stroke="${colorOf(c)}" stroke-width="2" stroke-linejoin="round" stroke-linecap="round"/></svg>`;
  };

  const noCourses = (title) => `<section class="card">${head('book', title)}
      <div class="empty kn-empty">Add your first course.
        <input class="field" data-key="course-new-${title}" data-enter="course.add" maxlength="120" placeholder="Course title, press Enter" aria-label="New course title"></div></section>`;

  Object.assign(W, {
    'learn-list'(s) {
      const k = s.knowledge;
      if (!k.courses.length) return noCourses('Learning');
      const rows = k.courses.map((c) => `<button class="kn-row" style="${cvars(c)}" data-act="course.open" data-id="${esc(c.id)}" aria-label="Open ${esc(c.title)}">
          <span class="kn-line"><i class="kn-dot"></i><b title="${esc(c.title)}">${esc(c.title)}</b><span class="kn-pct">${c.percent}%</span></span>
          <span class="kn-bar"><span style="width:${clamp(c.percent, 0, 100)}%"></span></span>
          <span class="kn-line small"><span>${c.lessonsDone}/${c.lessonsTotal || '?'} lessons</span><span>${esc(c.status === 'Active' ? c.schedule : c.status)} · ${esc(c.time)}</span></span></button>`).join('');
      return `<section class="card">${head('book', 'Learning', `${k.done} of ${k.scheduled} today`)}
        <div class="scroll kn-list" data-scroll="kn-list">${rows}</div>
        <div class="add"><input class="field" data-key="course-new" data-enter="course.add" maxlength="120" placeholder="Add a course, press Enter" aria-label="New course"></div></section>`;
    },

    'learn-focus'(s) {
      const k = s.knowledge, list = k.courses;
      if (!list.length) return noCourses('Focus');
      if (!S.focusId || !list.some((c) => c.id === S.focusId)) S.focusId = k.focusId || list[0].id;
      const at = list.findIndex((c) => c.id === S.focusId), c = list[at];
      const goalPct = c.minutes ? clamp(c.minutesToday / c.minutes * 100, 0, 100) : 0;
      const mx = Math.max(c.minutes, ...c.week.map((d) => d.value)) || 1;
      const bars = c.week.map((d) => `<div class="kn-col${d.isToday ? ' today' : ''}" title="${esc(d.date)}: ${d.value} min">
          <b class="${d.value >= c.minutes ? 'full' : d.value > 0 ? 'part' : ''}" style="height:${Math.max(4, d.value / mx * 100)}%"></b><span>${esc(d.day)}</span></div>`).join('');
      const step = (dir, glyph) => list.length > 1
        ? `<button class="round sm" data-act="course.focus" data-v="${dir}" aria-label="${dir < 0 ? 'Previous' : 'Next'} course">${glyph}</button>` : '';
      return `<section class="card kn-focus" style="${cvars(c)}">
        <div class="kn-top" data-act="course.open" data-id="${esc(c.id)}" role="button" tabindex="0" aria-label="Open ${esc(c.title)}">
          <div class="kn-cover"><b>${esc(c.monogram)}</b><span>${Math.max(0, c.lessonsTotal - c.lessonsDone)} LEFT</span></div>
          <div class="kn-info"><div class="kn-title">${esc(c.title)}</div>
            ${c.nextLesson ? `<div class="muted">Next: ${esc(c.nextLesson)}</div>` : ''}
            <div class="muted">${esc(c.schedule)} at ${esc(c.time)}</div></div>
          ${cring(c, 84, 9)}</div>
        <span class="lbl">Today</span>
        <div class="kn-today"><div class="big">${c.minutesToday}<small> / ${c.minutes} min</small></div>
          <div class="rd-step"><button class="round sm ghost" data-act="course.minutes" data-id="${esc(c.id)}" data-v="-10" aria-label="Take back 10 minutes">−</button>
            <span>10 min</span><button class="round sm" data-act="course.minutes" data-id="${esc(c.id)}" data-v="10" aria-label="Add 10 minutes">+</button></div></div>
        <div class="kn-bar"><span style="width:${goalPct}%"></span></div>
        <span class="lbl">Last 7 days · ${c.weekMinutes} min</span>
        <div class="kn-bars">${bars}</div>
        <div class="kn-foot"><div class="rd-switch">${step(-1, '‹')}<span class="rd-count"><b>${at + 1}</b> of ${list.length}</span>${step(1, '›')}</div>
          <span class="muted">${c.streak} day streak</span></div></section>`;
    },

    'learn-today'(s) {
      const k = s.knowledge;
      const pct = k.goalToday ? clamp(k.minutesToday / k.goalToday * 100, 0, 100) : 0;
      const rows = k.sessions.map((x) => {
        const c = courseById(s, x.courseId);
        if (!c) return '';
        const done = x.status === 'done';
        return `<div class="kn-sess ${x.status}" style="${cvars(c)}">
          <span class="kn-time">${esc(x.time)}</span><i class="kn-node${done ? ' on' : ''}"></i>
          <div class="kn-card" data-act="course.open" data-id="${esc(c.id)}" role="button" tabindex="0" aria-label="Open ${esc(c.title)}">
            <span><b>${esc(c.shortName)}</b><em class="kn-badge ${x.status}">${BADGE[x.status]}</em></span>
            <small>${c.minutes} min${c.nextLesson ? ' · ' + esc(c.nextLesson) : ''}</small></div>
          <button class="kn-tick${done ? ' on' : ''}" role="checkbox" aria-checked="${done}" data-act="session.toggle" data-id="${esc(c.id)}"
            aria-label="${done ? 'Not done' : 'Done'}: ${esc(c.shortName)}">${ICON.tick}</button></div>`;
      }).join('');
      const note = ['Chaathan walks in 10 min before each session.',
        k.notToday.length ? `${k.notToday.join('; ')}, so ${k.notToday.length === 1 ? 'it is' : 'they are'} not listed today.` : ''].join(' ');
      return `<section class="card">${head('cal', k.todayLabel, `${k.minutesToday} of ${k.goalToday} min`)}
        <div class="kn-bar accent"><span style="width:${pct}%"></span></div>
        <div class="scroll kn-timeline" data-scroll="kn-today">${rows || `<div class="empty">${k.courses.length ? 'No sessions today.' : 'Add a course to plan its sessions.'}</div>`}</div>
        ${k.courses.length ? `<div class="muted kn-note">${esc(note)}</div>` : ''}</section>`;
    },

    'learn-tiles'(s) {
      const k = s.knowledge;
      const tiles = k.courses.map((c) => `<button class="kn-tile" style="${cvars(c)}" data-act="course.open" data-id="${esc(c.id)}" aria-label="Open ${esc(c.title)}">
          ${cring(c, 64, 7)}<b>${esc(c.shortName)}</b>${spark(c)}<small>${c.weekMinutes} min this week</small></button>`).join('');
      return `<section class="card">${head('chart', 'Progress')}
        <div class="scroll kn-tiles" data-scroll="kn-tiles">${tiles}
          <button class="kn-tile add" data-act="course.new" aria-label="Add a course"><span>+</span>Add course</button></div></section>`;
    },

    'learn-streak'(s) {
      const k = s.knowledge;
      const rows = k.weeks.map((w) => `<span class="kn-wk">${esc(w.label)}</span>${w.days.map((d) =>
        `<i class="kl${d.level < 0 ? 'f' : d.level}${d.isToday ? ' today' : ''}" title="${esc(d.date)}: ${d.minutes} min"></i>`).join('')}`).join('');
      const todayCell = k.weeks.flatMap((w) => w.days).find((d) => d.isToday);
      const tday = todayCell ? new Date(todayCell.date + 'T12:00') : null;
      const label = tday ? `${DAY_NAME[tday.getDay()].slice(0, 3)} ${tday.getDate()}` : '';
      const legend = `<span class="legend">${esc(label)} is today · Less <i class="kl0"></i><i class="kl1"></i><i class="kl2"></i><i class="kl3"></i><i class="kl4"></i> More</span>`;
      return `<section class="card">${head('grid', 'Study streak', legend)}
        <div class="kn-stats"><div><b class="accent">${k.streak}</b><small>day streak</small></div>
          <div><b>${k.weekHours}<em>h</em></b><small>last 7 days</small></div>
          <div><b>${k.totalHours}<em>h</em></b><small>all courses</small></div></div>
        <div class="kn-heat"><span></span>${DAYS_M.map((d) => `<span class="kn-wd">${DAY_LETTER[d]}</span>`).join('')}${rows}</div></section>`;
    },

    'learn-calendar'(s) {
      const k = s.knowledge, [y, m, d] = s.today.split('-').map(Number);
      const first = new Date(y, m - 1 + S.monthOffset, 1), start = new Date(first);
      start.setDate(1 - (first.getDay() + 6) % 7);
      const sel = S.calDay || s.today;
      let cells = DAYS_M.map((w) => `<span class="wd">${DAY_LETTER[w]}</span>`).join('');
      for (let i = 0; i < 42; i++) {
        const c = new Date(start); c.setDate(start.getDate() + i);
        const date = isoOf(c), today = date === s.today;
        cells += `<button class="d${c.getMonth() !== first.getMonth() ? ' out' : ''}${today ? ' today' : ''}${date === sel ? ' open' : ''}"
          data-act="kn.day" data-v="${date}" aria-label="${c.toDateString()}">${c.getDate()}${courseDots(k, c)}</button>`;
      }
      const day = new Date(sel + 'T12:00');
      const agenda = coursesOn(k, day).map((c) => `<button class="kn-agenda" style="${cvars(c)}" data-act="course.open" data-id="${esc(c.id)}">
          <i></i><b>${esc(c.time)}</b><span>${esc(c.shortName)}</span><small>${c.minutes} min</small></button>`).join('');
      const nav = `<button class="btn small icon" data-act="month" data-v="-1" aria-label="Previous month">‹</button>
        ${S.monthOffset ? '<button class="btn small" data-act="month" data-v="0">Today</button>' : ''}
        <button class="btn small icon" data-act="month" data-v="1" aria-label="Next month">›</button>`;
      return `<section class="card">${head('cal', `${MONTHS[first.getMonth()]} ${first.getFullYear()}`, nav)}
        <div class="month kn-month">${cells}</div>
        <div class="kn-day"><span class="lbl">${esc(DAY_NAME[day.getDay()])}, ${esc(MONTHS[day.getMonth()])} ${day.getDate()}${sel === s.today ? ' · Today' : ''}</span>
          <div class="scroll" data-scroll="kn-agenda">${agenda || '<div class="empty">Nothing scheduled.</div>'}</div></div>
        <button class="kn-switch small${k.inCalendar ? ' on' : ''}" role="switch" aria-checked="${k.inCalendar}" data-act="learning.calendar"><i></i>Show learning sessions in the Today calendar</button></section>`;
    },
  });

  /** Courses shown on a calendar day: active, on that weekday, with Show in calendar on. */
  function coursesOn(k, day) {
    if (!k) return [];
    return k.courses.filter((c) => c.status === 'Active' && c.showInCalendar && c.days.includes(day.getDay()))
      .sort((a, b) => a.time.localeCompare(b.time));
  }

  function courseDots(k, day) {
    const on = coursesOn(k, day).slice(0, 5);
    return on.length ? `<span class="kn-dots" aria-hidden="true">${on.map((c) => `<i style="background:${colorOf(c)}"></i>`).join('')}</span>` : '';
  }

  // ---- the course detail panel ------------------------------------------------------------------

  function donut(c) {
    const parts = c.modules.filter((m) => m.minutes > 0), total = parts.reduce((a, m) => a + m.minutes, 0);
    const legend = c.modules.map((m, i) => `<li><i style="background:${colorOf(c)};opacity:${[1, 0.72, 0.5, 0.32][i % 4]}"></i>
        <span>${esc(m.name)}${m.total ? ` <em>${m.done}/${m.total}</em>` : ''}</span><b>${hoursOf(m.minutes)} h</b></li>`).join('');
    if (!total) return `<div class="kn-donut empty">No study time logged yet.</div>${legend ? `<ul class="kn-legend">${legend}</ul>` : ''}`;
    const arc = (a0, a1, R, r) => {
      const p = (a, rad) => [(80 + rad * Math.sin(a)).toFixed(2), (80 - rad * Math.cos(a)).toFixed(2)];
      const L = a1 - a0 > Math.PI ? 1 : 0, A = p(a0, R), B = p(a1, R), C = p(a1, r), D = p(a0, r);
      return `M${A[0]} ${A[1]}A${R} ${R} 0 ${L} 1 ${B[0]} ${B[1]}L${C[0]} ${C[1]}A${r} ${r} 0 ${L} 0 ${D[0]} ${D[1]}Z`;
    };
    let a = 0;
    const gap = parts.length > 1 ? 0.03 : 0;
    const segs = parts.map((m) => {
      const i = c.modules.indexOf(m), sweep = m.minutes / total * 2 * Math.PI;
      const path = sweep >= 2 * Math.PI - 0.001
        ? `<circle cx="80" cy="80" r="65" fill="none" stroke="${colorOf(c)}" stroke-width="26"/>`
        : `<path d="${arc(a + gap / 2, a + sweep - gap / 2, 78, 52)}" fill="${colorOf(c)}" opacity="${[1, 0.72, 0.5, 0.32][i % 4]}"><title>${esc(m.name)}: ${hoursOf(m.minutes)} h</title></path>`;
      a += sweep;
      return path;
    }).join('');
    return `<div class="kn-donut"><svg width="160" height="160" viewBox="0 0 160 160" role="img" aria-label="Time by module">${segs}</svg>
        <span><b>${hoursOf(total)}h</b>total</span></div><ul class="kn-legend">${legend}</ul>`;
  }

  function lineChart(c) {
    const vals = c.last14.map((d) => d.value), W2 = 400, H = 150, P = 8;
    const ymax = Math.max(c.minutes, ...vals, 1) * 1.2;
    const x = (i) => P + i * (W2 - 2 * P) / 13, y = (v) => H - P - v / ymax * (H - 2 * P);
    const pts = vals.map((v, i) => `${x(i).toFixed(1)},${y(v).toFixed(1)}`);
    const area = `M${x(0)},${H - P} L${pts.join(' L')} L${x(13)},${H - P} Z`;
    const dots = c.last14.map((d, i) => `<circle cx="${x(i).toFixed(1)}" cy="${y(d.value).toFixed(1)}" r="4" fill="var(--bg)" stroke="${colorOf(c)}" stroke-width="2"><title>${esc(d.day)}: ${d.value} min</title></circle>`).join('');
    return `<svg class="kn-line" viewBox="0 0 ${W2} ${H}" preserveAspectRatio="none" role="img" aria-label="Minutes per day, last 14 days">
        <line x1="${P}" x2="${W2 - P}" y1="${y(c.minutes).toFixed(1)}" y2="${y(c.minutes).toFixed(1)}" stroke="var(--faint2)" stroke-dasharray="5 5"/>
        <path d="${area}" fill="${colorOf(c)}" fill-opacity=".14"/>
        <polyline points="${pts.join(' ')}" fill="none" stroke="${colorOf(c)}" stroke-width="3" stroke-linejoin="round"/>${dots}</svg>
      <div class="kn-axis"><span>${esc(c.last14[0].day)}</span><span>${esc(c.last14[7].day)}</span><span>Today</span></div>`;
  }

  function courseForm(c) {
    const swatches = S.snap.knowledge.palette.map((p) => `<button class="kn-swatch${(c ? colorOf(c) : S.snap.knowledge.palette[0]).toUpperCase() === p.toUpperCase() ? ' on' : ''}"
        style="background:${p}" data-act="course.color" data-v="${p}" aria-label="Colour ${p}" aria-pressed="${c && colorOf(c).toUpperCase() === p.toUpperCase()}"></button>`).join('');
    const statuses = ['Active', 'Paused', 'Done'].map((t) => `<option${c && c.status === t ? ' selected' : ''}>${t}</option>`).join('');
    return `<div class="kn-form">
      <label class="f wide"><span>Title</span>${editBox('cf-title', c ? c.title : '', 'maxlength="120" data-enter="course.save"')}</label>
      <label class="f"><span>Short name</span>${editBox('cf-short', c ? c.shortName : '', 'maxlength="24" data-enter="course.save"')}</label>
      <label class="f"><span>Monogram</span>${editBox('cf-mono', c ? c.monogram : '', 'maxlength="2" data-enter="course.save"')}</label>
      ${c && (c.syllabus || []).length ? '<div class="f wide kn-derived">Lessons, the next lesson and the sections come from the syllabus below.</div>' : `
      <label class="f"><span>Lessons done</span>${editBox('cf-done', c ? c.lessonsDone : 0, 'type="number" min="0" data-enter="course.save"')}</label>
      <label class="f"><span>Lessons in all</span>${editBox('cf-total', c ? c.lessonsTotal : 0, 'type="number" min="0" data-enter="course.save"')}</label>
      <label class="f wide"><span>Next lesson</span>${editBox('cf-next', c ? c.nextLesson : '', 'maxlength="120" data-enter="course.save"')}</label>
      <label class="f wide"><span>Modules <em>Name:done/total; …</em></span>${editBox('cf-modules', c ? c.modulesText : '', 'maxlength="1000" placeholder="Basics:0/6; Indexes:0/4" data-enter="course.save"')}</label>`}
      <label class="f"><span>Finish by <em>optional</em></span>${editBox('cf-target', c && c.targetDate ? c.targetDate : '', 'type="date"')}</label>
      <label class="f"><span>Status</span><select class="field small" data-key="cf-status">${statuses}</select></label>
      <div class="f wide"><span>Colour</span><div class="kn-swatches">${swatches}</div></div>
      <div class="rd-formbtns"><button class="btn primary" data-act="course.save">Save</button><button class="btn" data-act="course.editoff">Cancel</button></div></div>`;
  }

  /** The syllabus: sections you can fold, each lesson ticked done, skipped or back to do. */
  function syllabus(c) {
    const secs = c.syllabus || [];
    const importBox = `<div class="kn-import">
        <textarea class="field" data-key="syl-text" rows="6" maxlength="20000" aria-label="Syllabus to add"
          placeholder="# Section heading&#10;- Lesson&#10;- Lesson&#10;# Next section&#10;- [x] A lesson already done"></textarea>
        <div class="rd-formbtns"><button class="btn small primary" data-act="syllabus.import" data-id="${esc(c.id)}">Add these lessons</button>
          ${secs.length ? '<button class="btn small" data-act="syllabus.paste">Cancel</button>' : ''}</div></div>`;
    if (!secs.length) {
      return `<div class="kn-chart"><span class="lbl">Syllabus</span>
        <div class="empty">No syllabus yet. Say “Chaathan, save the plan” in your learning chat once the plan is final, or paste one here: a line starting with # is a section, every other line is a lesson.</div>
        ${importBox}</div>`;
    }
    const body = secs.map((sec, i) => {
      const key = c.id + '|' + sec.name, finished = sec.done + sec.skipped === sec.lessons.length;
      const open = key in S.secOpen ? S.secOpen[key] : !finished;
      const rows = sec.lessons.map((l) => {
        const done = l.state === 'done', skipped = l.state === 'skipped';
        return `<li class="kn-les ${l.state}${l.isNext ? ' next' : ''}">
          <button class="kn-lcheck" role="checkbox" aria-checked="${done}" data-act="lesson.state" data-id="${esc(l.id)}" data-v="${done ? 'todo' : 'done'}"
            aria-label="${done ? 'Not done' : 'Done'}: ${esc(l.title)}" ${skipped ? 'disabled' : ''}>${ICON.tick}</button>
          <span class="t" title="${esc(l.title)}">${esc(l.title)}</span>
          ${l.isNext ? '<em class="kn-badge next">Next</em>' : done && l.doneOn ? `<small>${esc(l.doneOn)}</small>` : skipped ? '<small>skipped</small>' : ''}
          <button class="btn small kn-skip" data-act="lesson.state" data-id="${esc(l.id)}" data-v="${skipped ? 'todo' : 'skipped'}"
            aria-label="${skipped ? 'Bring back' : 'Skip'}: ${esc(l.title)}">${skipped ? 'Bring back' : 'Skip'}</button>
          <button class="x" data-act="lesson.delete" data-id="${esc(l.id)}" aria-label="Remove lesson: ${esc(l.title)}">×</button></li>`;
      }).join('');
      const pct = sec.total ? clamp(sec.done / sec.total * 100, 0, 100) : 100;
      return `<div class="kn-sec${open ? ' open' : ''}">
        <button class="kn-sechead" data-act="sec.toggle" data-v="${esc(key)}" aria-expanded="${open}">
          <span class="kn-caret" aria-hidden="true">›</span><b>${esc(sec.name)}</b>
          <span class="kn-secbar"><span style="width:${pct}%"></span></span><span class="kn-seccount">${sec.done}/${sec.total}${sec.skipped ? ` · ${sec.skipped} skipped` : ''}</span></button>
        ${open ? `<ul class="kn-lessons">${rows}
          <li class="kn-ladd"><input class="field small" data-key="la-${i}" data-enter="lesson.add" data-course="${esc(c.id)}" data-section="${esc(sec.name)}"
            maxlength="120" placeholder="Add a lesson to ${esc(sec.name)}, press Enter" aria-label="New lesson in ${esc(sec.name)}"></li></ul>` : ''}</div>`;
    }).join('');
    return `<div class="kn-chart"><span class="lbl">Syllabus <em>${c.lessonsDone} of ${c.lessonsTotal} lessons${c.skipped ? ` · ${c.skipped} skipped` : ''}</em>
        <button class="btn small kn-lblbtn" data-act="syllabus.paste">${S.pasteOpen ? 'Close' : '+ Sections or lessons'}</button></span>
      ${S.pasteOpen ? importBox : ''}<div class="kn-syllabus">${body}</div></div>`;
  }

  function coursePanel(s, entering) {
    if (!S.courseId) return '';
    const c = courseById(s, S.courseId);
    if (!c) { S.courseId = null; return ''; }
    const del = S.confirm === 'course-' + c.id;
    const pills = DAYS_M.map((d) => {
      const on = c.days.includes(d);
      return `<button class="kn-pill${on ? ' on' : ''}" aria-pressed="${on}" data-act="course.day" data-id="${esc(c.id)}" data-v="${d}" aria-label="${DAY_NAME[d]}">${DAY_LETTER[d]}</button>`;
    }).join('');
    const toggle = (key, on, label) => `<button class="kn-switch${on ? ' on' : ''}" role="switch" aria-checked="${on}" data-act="course.flag" data-id="${esc(c.id)}" data-v="${key}"><i></i>${esc(label)}</button>`;
    const recent = c.recent.map((r) => `<li><span class="kn-src ${esc(r.source.toLowerCase())}">${esc(r.source)}</span>
        <div><b>${esc(r.date)}${r.time ? ' · ' + esc(r.time) : ''} · ${r.minutes} min${r.lessons ? ` · ${plural(r.lessons, 'lesson', 'lessons')}` : ''}${r.confidence ? ` · confidence ${r.confidence}/5` : ''}</b>
          <span>${esc(r.takeaways || r.title)}</span></div>
        ${r.pageId ? `<button class="btn small" data-act="notion.open" data-id="${esc(r.pageId)}" aria-label="Open this session in Notion">Notion ↗</button>` : ''}</li>`).join('');
    const stat = (label, value) => `<div class="kn-stat"><span class="lbl">${label}</span><b>${value}</b></div>`;
    return `<div class="ds-back${entering ? ' enter' : ''}" data-act="course.close"></div>
      <section class="ds card kn-panel${entering ? ' enter' : ''}" style="${cvars(c)}" role="dialog" aria-modal="true" aria-label="${esc(c.title)}">
        <header class="ds-head"><div class="kn-cover small"><b>${esc(c.monogram)}</b></div>
          <div class="ds-title"><h2>${esc(c.title)}</h2>
            <span>${c.lessonsDone} of ${c.lessonsTotal || '?'} lessons · ${c.percent}%${c.nextLesson ? ' · Next: ' + esc(c.nextLesson) : ''}</span></div>
          ${(c.syllabus || []).length ? '' : `<div class="rd-step"><button class="round sm ghost" data-act="course.lessons" data-id="${esc(c.id)}" data-v="-1" aria-label="One lesson less">−</button>
            <span>lesson</span><button class="round sm" data-act="course.lessons" data-id="${esc(c.id)}" data-v="1" aria-label="One lesson more">+</button></div>`}
          <button class="btn small" data-act="course.edit">${S.courseEdit ? 'Close edit' : 'Edit'}</button>
          <button class="btn icon" data-act="course.close" aria-label="Close" title="Close (Esc)">×</button></header>
        ${S.courseEdit ? courseForm(c) : ''}
        <div class="kn-stats4">${stat('Total time', `${hoursOf(c.totalMinutes)}<small> h</small>`)}${stat('Streak', `${c.streak}<small> days</small>`)}
          ${stat('Today', `${c.minutesToday}<small> / ${c.minutes} min</small>`)}${stat('Finish by', esc(c.finishBy))}</div>
        ${syllabus(c)}
        <div class="kn-charts"><div class="kn-chart"><span class="lbl">Time by module</span><div class="kn-donutrow">${donut(c)}</div></div>
          <div class="kn-chart"><span class="lbl">Minutes per day · 14 days <em>- - goal ${c.minutes} min</em></span>${lineChart(c)}</div></div>
        <div class="kn-chart"><span class="lbl">Daily schedule <em>${esc(c.schedule)} at ${esc(c.time)} · ${c.minutes} min</em></span>
          <div class="kn-sched">${pills}<label>Time <input class="field small" type="time" data-key="cs-time" data-change="course.time" data-id="${esc(c.id)}" value="${esc(c.time)}"></label>
            <label>Minutes <input class="field small" type="number" min="5" max="600" step="5" data-key="cs-min" data-change="course.time" data-id="${esc(c.id)}" value="${c.minutes}" style="width:76px"></label></div>
          <div class="kn-sched">${toggle('showInCalendar', c.showInCalendar, 'Show in calendar')}${toggle('remindBefore', c.remindBefore, 'Chaathan reminds me 10 min before')}</div></div>
        <div class="kn-chart"><span class="lbl">Recent sessions <em>from the Notion Learning Log · say “Chaathan, log it” after a chat</em></span>
          ${recent ? `<ul class="kn-recent">${recent}</ul>` : '<div class="empty">No sessions logged yet.</div>'}</div>
        <div class="kn-panelfoot"><button class="btn${del ? ' danger' : ''}" data-act="course.delete" data-id="${esc(c.id)}">${del ? 'Click again to delete' : 'Delete course'}</button></div>
      </section>`;
  }

  // ---- projects: work and personal, time spent, the working day ----------------------------------
  // Four widgets and a detail panel. A project's colour is checked by colorOf before it goes into a style.

  const projectById = (s, id) => (s.projects ? s.projects.projects.find((p) => p.id === id) : null);
  const fmtMin = (min) => {
    const m = Math.max(0, Math.round(min || 0));
    return m < 60 ? `${m} min` : `${Math.floor(m / 60)}h${m % 60 ? ' ' + String(m % 60).padStart(2, '0') + 'm' : ''}`;
  };
  const hrs = (min) => (Math.round((min || 0) / 6) / 10).toString();
  const KIND = { work: 'Work', personal: 'Personal' };
  const CAL_SHOWS = { meetings: 'Meetings only', learning: '+ Learning', projects: '+ Projects', all: 'Everything' };
  const CAL_HINT = {
    meetings: 'Meetings and habits with a time.',
    learning: 'Meetings, habits and your learning sessions.',
    projects: 'Meetings, habits, project blocks and your working hours.',
    all: 'Meetings, habits, learning sessions, project blocks and your working hours.',
  };

  /** One day's working time per project, side by side in the project's colour, on a scale from h0 to h1. */
  function laneBands(lanes, h0, h1, named) {
    const pct = (h) => (h - h0) / (h1 - h0) * 100, wide = 100 / lanes.length;
    return lanes.map((l, i) => `<div class="wk-work lane${lanes.length > 2 ? ' many' : ''}" style="${cvars(l)};top:${pct(l.from)}%;height:${pct(l.to) - pct(l.from)}%;left:${i * wide}%;width:${wide}%"
        data-act="project.open" data-id="${esc(l.projectId)}" title="${esc(l.name)}: works ${esc(l.start)}–${esc(l.end)}">${named ? `<b>${esc(l.name)}</b>` : ''}</div>`).join('');
  }

  /** The working week, Monday to Sunday, with the projects' names and times under it. */
  function miniWeek(pr) {
    const lanes = pr.lanes;
    if (!lanes.length) return '<div class="pj-mini"><div class="empty">Add a work project to see its hours here.</div></div>';
    const h0 = Math.floor(Math.min(...lanes.map((l) => l.from))), h1 = Math.ceil(Math.max(...lanes.map((l) => l.to)));
    const step = Math.max(1, Math.ceil((h1 - h0) / 5)), marks = [];
    for (let h = h0; h <= h1; h += step) marks.push(`<span style="top:${(h - h0) / (h1 - h0) * 100}%">${String(h).padStart(2, '0')}:00</span>`);
    const cols = DAYS_M.map((d, i) => `<div class="pj-mday${pr.week[i].isToday ? ' today' : ''}"><span>${DAY_LETTER[d]}</span>
        <div>${pr.hours.days.includes(d) ? laneBands(lanes, h0, h1, false) : ''}</div></div>`).join('');
    const key = lanes.map((l) => `<button class="pj-mkey" style="${cvars(l)}" data-act="project.open" data-id="${esc(l.projectId)}"><i class="kn-dot"></i>${esc(l.name)} <small>${esc(l.start)}–${esc(l.end)}</small></button>`).join('');
    return `<div class="pj-mini"><div class="pj-mweek"><div class="pj-mhours">${marks.join('')}</div>${cols}</div><div class="pj-mkeys">${key}</div></div>`;
  }

  /** The main calendar setting, as radio buttons. */
  function calShowsRadios(pr, compact) {
    const radios = pr.calendarChoices.map((v) => `<label class="pj-radio${pr.calendarShows === v ? ' on' : ''}">
        <input type="radio" name="cal-shows${compact ? '-c' : ''}" value="${esc(v)}" data-change="calendar.shows" ${pr.calendarShows === v ? 'checked' : ''}>
        <span>${esc(CAL_SHOWS[v] || v)}</span></label>`).join('');
    return `<div class="pj-radios${compact ? ' compact' : ''}" role="radiogroup" aria-label="The Week calendar shows">${radios}</div>`;
  }

  /** Custom time: a project, a day, then a from–to range or a duration, and a note. */
  function customForm(s, fixedId) {
    const pr = s.projects, active = pr.projects.filter((p) => p.status === 'Active' || p.id === fixedId);
    if (!active.length) return '<div class="muted">Add a project first.</div>';
    const pick = fixedId || S.customProject || (pr.timer && pr.timer.projectId) || active[0].id;
    const [y, m, d] = s.today.split('-').map(Number), min = new Date(y, m - 1, d - 30);
    const select = fixedId ? '' : `<label class="f"><span>Project</span><select class="field small" data-key="ct-project">${active.map((p) =>
      `<option value="${esc(p.id)}"${p.id === pick ? ' selected' : ''}>${esc(p.name)}</option>`).join('')}</select></label>`;
    return `<div class="pj-custom" data-project="${esc(pick)}">
      <div class="pj-cgrid">${select}
        <label class="f"><span>Day</span>${editBox('ct-date', s.today, `type="date" max="${esc(s.today)}" min="${isoOf(min)}"`)}</label>
        <label class="f"><span>From</span>${editBox('ct-from', '', 'type="time"')}</label>
        <label class="f"><span>To</span>${editBox('ct-to', '', 'type="time"')}</label>
        <label class="f"><span>or hours</span>${editBox('ct-h', '', 'type="number" min="0" max="24" placeholder="h" data-enter="custom.save"')}</label>
        <label class="f"><span>minutes</span>${editBox('ct-m', '', 'type="number" min="0" max="59" step="5" placeholder="min" data-enter="custom.save"')}</label>
        <label class="f wide"><span>What you did <em>optional</em></span>${editBox('ct-note', '', 'maxlength="500" data-enter="custom.save"')}</label></div>
      ${S.customError ? `<div class="warn">${esc(S.customError)}</div>` : ''}
      <div class="rd-formbtns"><button class="btn small primary" data-act="custom.save">Log time</button><button class="btn small" data-act="custom.close">Cancel</button></div></div>`;
  }

  const noProjects = (title) => `<section class="card">${head('grid', title)}
      <div class="empty kn-empty">Add your first project.
        <input class="field" data-key="project-new-${title}" data-enter="project.add" maxlength="60" placeholder="Project name, press Enter" aria-label="New project name"></div></section>`;

  const playBtn = (p, running) => running
    ? `<button class="pj-play on" data-act="timer.stop" aria-label="Stop the timer on ${esc(p.name)}" title="Stop">■</button>`
    : `<button class="pj-play" data-act="timer.start" data-id="${esc(p.id)}" aria-label="Start the timer on ${esc(p.name)}" title="Start the timer">▶</button>`;

  const deadlineText = (p) => p.deadline == null ? '' : p.daysLeft < 0 ? `<span class="warn">due ${esc(p.deadlineText)} · ${-p.daysLeft} d late</span>`
    : p.daysLeft === 0 ? '<span class="warn">due today</span>' : `due ${esc(p.deadlineText)} · ${p.daysLeft} d`;

  // Learning shows on this tab in weeks with study time, until its switch says otherwise.
  const showsLearning = (pr) => S.projLearning ?? pr.learningWeek > 0;

  Object.assign(W, {
    'proj-list'(s) {
      const pr = s.projects;
      if (!pr.projects.length) return noProjects('Projects');
      const filter = S.projFilter || 'all';
      const list = pr.projects.filter((p) => filter === 'all' || p.kind === filter);
      const seg = `<div class="seg" role="group" aria-label="Show">${['all', 'work', 'personal'].map((f) =>
        `<button class="${filter === f ? 'on' : ''}" data-act="proj.filter" data-v="${f}" aria-pressed="${filter === f}">${f === 'all' ? 'All' : KIND[f]}</button>`).join('')}</div>`;
      const rows = list.map((p) => {
        const target = p.weeklyHours * 60, pct = target ? clamp(p.weekMinutes / target * 100, 0, 100) : 0;
        return `<div class="kn-row pj-row${p.status !== 'Active' ? ' rest' : ''}" style="${cvars(p)}" data-act="project.open" data-id="${esc(p.id)}" role="button" tabindex="0" aria-label="Open ${esc(p.name)}">
          <span class="kn-line"><i class="kn-dot"></i><b title="${esc(p.name)}">${esc(p.name)}</b>
            <em class="pj-kind ${esc(p.kind)}">${esc(KIND[p.kind])}</em>${p.status !== 'Active' ? `<em class="pj-kind">${esc(p.status)}</em>` : ''}
            <span class="kn-pct">${hrs(p.weekMinutes)}${target ? ` / ${p.weeklyHours}` : ''} h</span>${p.status === 'Active' ? playBtn(p, p.running) : ''}</span>
          ${target ? `<span class="kn-bar"><span style="width:${pct}%"></span></span>` : ''}
          <span class="kn-line small"><span>${p.openNotes ? plural(p.openNotes, 'open note', 'open notes') : 'No open notes'}</span><span>${deadlineText(p) || esc(p.schedule)}</span></span></div>`;
      }).join('');
      return `<section class="card">${head('grid', 'Projects', seg)}
        <div class="scroll kn-list" data-scroll="pj-list">${rows || `<div class="empty">No ${esc(KIND[filter] || '').toLowerCase()} projects yet.</div>`}</div>
        <div class="add"><input class="field" data-key="project-new" data-enter="project.add" maxlength="60"
          placeholder="Add a ${filter === 'personal' ? 'personal' : 'work'} project, press Enter" aria-label="New project"></div></section>`;
    },

    'proj-today'(s, w) {
      const pr = s.projects, t = pr.timer, h = pr.hours;
      let timer;
      if (t) {
        const p = projectById(s, t.projectId);
        timer = `<div class="pj-timer on" style="${p ? cvars(p) : ''}"><span class="lbl">Timer · since ${esc(t.started)}</span>
          <div class="pj-tline"><div class="big">${esc(fmtMin(t.minutes))}</div>
            <button class="pj-tname" data-act="project.open" data-id="${esc(t.projectId)}">${esc(p ? p.name : '')}</button>
            <button class="btn primary" data-act="timer.stop">Stop</button></div></div>`;
      } else {
        const active = pr.projects.filter((p) => p.status === 'Active');
        timer = `<div class="pj-timer"><span class="lbl">Start the timer on</span>
          <div class="pj-chips">${active.map((p) => `<button class="pj-chip" style="${cvars(p)}" data-act="timer.start" data-id="${esc(p.id)}"><i></i>${esc(p.name)}</button>`).join('')
            || '<span class="muted">Add a project first.</span>'}</div></div>`;
      }
      const target = h.workdayToday ? h.hoursPerDay * 60 : 0;
      const workPct = target ? clamp(pr.workToday / target * 100, 0, 100) : 0;
      const day = h.workdayToday
        ? `<div class="pj-day"><span>${esc(h.start)}</span><div class="pj-daybar"><span style="width:${h.dayPercent}%"></span><i style="left:${h.dayPercent}%"></i></div><span>${esc(h.end)}</span></div>
           <div class="muted">${h.inHours ? `Working hours · ${h.dayPercent}% gone` : h.dayPercent >= 100 ? 'Working day over' : 'Before working hours'}</div>`
        : '<div class="muted">Not a working day.</div>';
      const tall = w.rows > 1;
      const custom = S.custom === 'card';
      const addBtn = custom ? '' : '<button class="btn small" data-act="custom.open" data-v="card" title="Log time the timer didn’t catch">+ Custom time</button>';
      return `<section class="card pj-today${tall ? ' tall' : ''}">${head('loop', 'Timer and today', addBtn)}
        ${custom ? customForm(s) : timer}
        <div class="pj-split">
          <div class="pj-num"><span class="lbl">Work</span><b>${hrs(pr.workToday)}<small>${target ? ` / ${hrs(target)}` : ''} h</small></b>
            ${target ? `<div class="kn-bar accent"><span style="width:${workPct}%"></span></div>` : ''}</div>
          <div class="pj-num"><span class="lbl">Personal</span><b>${hrs(pr.personalToday)}<small> h</small></b></div>
          ${showsLearning(pr) ? `<button class="pj-num" data-act="tab" data-v="knowledge"><span class="lbl">Learning →</span><b>${hrs(pr.learningToday)}<small> h</small></b></button>` : ''}
        </div>
        ${day}</section>`;
    },

    'proj-week'(s, w) {
      const pr = s.projects;
      const learning = showsLearning(pr), studied = (d) => learning ? d.learning : 0;
      const mx = Math.max(60, ...pr.week.map((d) => d.work + d.personal + studied(d)), pr.hours.hoursPerDay * 60);
      // Each project in its own colour, work at the bottom, then personal, then learning.
      const stacked = [...pr.projects.filter((p) => p.kind === 'personal'), ...pr.projects.filter((p) => p.kind !== 'personal')];
      const cols = pr.week.map((d, i) => {
        const seg = (v, attrs, css = '') => v > 0 ? `<b ${attrs} style="${css}height:${v / mx * 100}%"></b>` : '';
        const spent = stacked.map((p) => ({ p, v: p.week[i].value })).filter((x) => x.v > 0);
        const names = spent.map((x) => `\n${x.p.name}: ${fmtMin(x.v)}`).join('');
        const total = d.work + d.personal + studied(d);
        return `<div class="pj-col${d.isToday ? ' today' : ''}${d.isFuture ? ' future' : ''}" title="${esc(d.day)}: work ${fmtMin(d.work)}, personal ${fmtMin(d.personal)}${learning ? `, learning ${fmtMin(d.learning)}` : ''}${esc(names)}">
          <div class="pj-stack">${seg(studied(d), 'class="l"')}${spent.map(({ p, v }) => seg(v, 'class="pj"', cvars(p) + ';')).join('')}</div>
          <small>${total ? hrs(total) : ''}</small><span>${esc(d.day.slice(0, 1))}</span></div>`;
      }).join('');
      const sw = `<button class="kn-switch small pj-learn${learning ? ' on' : ''}" role="switch" aria-checked="${learning}" data-act="proj.learning" title="Study time from the Knowledge tab"><i></i>Learning</button>`;
      const targets = w.rows > 1 ? `<div class="pj-targets">${pr.projects.filter((p) => p.status === 'Active' || p.weekMinutes > 0).map((p) => {
        const t = p.weeklyHours * 60;
        return `<button class="pj-target" style="${cvars(p)}" data-act="project.open" data-id="${esc(p.id)}"><span><i class="kn-dot"></i>${esc(p.name)}</span>
          <span class="kn-bar"><span style="width:${t ? clamp(p.weekMinutes / t * 100, 0, 100) : 0}%"></span></span><b>${hrs(p.weekMinutes)}${t ? ` / ${p.weeklyHours}` : ''} h</b></button>`;
      }).join('')}</div>` : '';
      const total = (v, cls, label, of) => `<div class="pj-tot">${cls ? `<i class="${cls}"></i>` : '<i></i>'}<span>${label}</span><b>${hrs(v)}${of ? `<small> / ${of}</small>` : ''} h</b></div>`;
      return `<section class="card">${head('chart', 'Time this week', sw)}
        <div class="pj-week"><div class="pj-cols">${cols}</div>
          <div class="pj-tots">${total(pr.workWeek, '', 'Work', pr.hours.weekHours)}${total(pr.personalWeek, '', 'Personal')}${learning ? total(pr.learningWeek, 'l', 'Learning') : ''}</div></div>
        ${targets}</section>`;
    },

    'proj-hours'(s) {
      const pr = s.projects, h = pr.hours;
      const pills = DAYS_M.map((d) => {
        const on = h.days.includes(d);
        return `<button class="kn-pill hb-pill${on ? ' on' : ''}" aria-pressed="${on}" data-act="workhours.day" data-v="${d}" aria-label="${DAY_NAME[d]}">${DAY_LETTER[d]}</button>`;
      }).join('');
      return `<section class="card pj-hours">${head('cal', 'Working hours and calendar', `${h.hoursPerDay} h a day · ${h.weekHours} h a week`)}
        <div class="pj-hbody"><div class="pj-hctl"><div class="pj-hrow"><label>From <input class="field small" type="time" data-key="wh-start" data-change="workhours" value="${esc(h.start)}"></label>
          <label>to <input class="field small" type="time" data-key="wh-end" data-change="workhours" value="${esc(h.end)}"></label></div>
        <div class="hb-days"><span class="muted">Working days</span>${pills}</div>
        <span class="lbl">The Week calendar shows</span>
        ${calShowsRadios(pr, false)}
        <div class="muted">${esc(CAL_HINT[pr.calendarShows] || '')}</div></div>
        ${miniWeek(pr)}</div></section>`;
    },
  });

  function projectForm(p) {
    const swatches = S.snap.projects.palette.map((c) => {
      const on = (S.pfColor || colorOf(p)).toUpperCase() === c.toUpperCase();
      return `<button class="kn-swatch${on ? ' on' : ''}" style="background:${c}" data-act="project.color" data-v="${c}" aria-label="Colour ${c}" aria-pressed="${on}"></button>`;
    }).join('');
    const statuses = ['Active', 'Paused', 'Done'].map((t) => `<option${p.status === t ? ' selected' : ''}>${t}</option>`).join('');
    const kinds = ['work', 'personal'].map((k) => `<label class="pj-radio${p.kind === k ? ' on' : ''}"><input type="radio" name="pf-kind" value="${k}" ${p.kind === k ? 'checked' : ''}><span>${KIND[k]}</span></label>`).join('');
    return `<div class="kn-form">
      <label class="f wide"><span>Name</span>${editBox('pf-name', p.name, 'maxlength="60" data-enter="project.save"')}</label>
      <div class="f"><span>Kind</span><div class="pj-radios compact" role="radiogroup" aria-label="Kind">${kinds}</div></div>
      <label class="f"><span>Status</span><select class="field small" data-key="pf-status">${statuses}</select></label>
      <label class="f"><span>Hours a week <em>0 for no target</em></span>${editBox('pf-hours', p.weeklyHours || '', 'type="number" min="0" max="100" step="0.5" data-enter="project.save"')}</label>
      <label class="f"><span>Deadline <em>optional</em></span>${editBox('pf-deadline', p.deadline || '', 'type="date"')}</label>
      <label class="f wide"><span>Description</span>${editBox('pf-desc', p.description, 'maxlength="500" data-enter="project.save"')}</label>
      <div class="f wide" role="group" aria-label="Daily working time"><span>Daily working time <em>empty for the usual ${esc(S.snap.projects.hours.start)}–${esc(S.snap.projects.hours.end)}</em></span>
        <div class="pj-ptime">${editBox('pf-from', p.workStart || '', 'type="time" aria-label="Works from"')}<span>to</span>${editBox('pf-to', p.workEnd || '', 'type="time" aria-label="Works to"')}
          <button class="btn small" data-act="project.cleartime">Clear</button></div>
        <div class="warn" id="pf-error" role="alert" hidden></div></div>
      <div class="f wide"><span>Colour</span><div class="kn-swatches">${swatches}</div></div>
      <div class="rd-formbtns"><button class="btn primary" data-act="project.save">Save</button><button class="btn" data-act="project.editoff">Cancel</button></div></div>`;
  }

  function projectPanel(s, entering) {
    if (!S.projectId) return '';
    const p = projectById(s, S.projectId);
    if (!p) { S.projectId = null; return ''; }
    const del = S.confirm === 'project-' + p.id;
    const stat = (label, value) => `<div class="kn-stat"><span class="lbl">${label}</span><b>${value}</b></div>`;
    const pills = DAYS_M.map((d) => {
      const on = p.days.includes(d);
      return `<button class="kn-pill${on ? ' on' : ''}" aria-pressed="${on}" data-act="project.day" data-id="${esc(p.id)}" data-v="${d}" aria-label="${DAY_NAME[d]}">${DAY_LETTER[d]}</button>`;
    }).join('');
    const notes = p.notes.map((n) => `<div class="item${n.done ? ' done' : ''}">
        ${check(n.done, 'note.toggle', n.id, (n.done ? 'Not done: ' : 'Done: ') + n.text)}
        <span class="text" title="${esc(n.text)}">${esc(n.text)}</span>
        <button class="btn small" data-act="note.unlink" data-id="${esc(n.id)}" title="Keep the note, take it off this project">Unlink</button>
        <button class="x" data-act="note.delete" data-id="${esc(n.id)}" aria-label="Delete note: ${esc(n.text)}">×</button></div>`).join('');
    const loose = s.notes.filter((n) => !n.projectId && !n.done);
    const link = loose.length ? `<select class="field small" data-change="note.link" aria-label="Add an existing note to this project">
        <option value="">Add an existing note…</option>${loose.map((n) => `<option value="${esc(n.id)}">${esc(n.text.length > 60 ? n.text.slice(0, 59) + '…' : n.text)}</option>`).join('')}</select>` : '';
    const recent = p.recent.map((r) => `<li><span class="kn-src">${esc(fmtMin(r.minutes))}</span>
        <div><b>${esc(r.date)}${r.start ? ' · from ' + esc(r.start) : ' · added by hand'}</b><span>${esc(r.note || '')}</span></div></li>`).join('');
    const target = p.weeklyHours * 60;
    return `<div class="ds-back${entering ? ' enter' : ''}" data-act="project.close"></div>
      <section class="ds card kn-panel${entering ? ' enter' : ''}" style="${cvars(p)}" role="dialog" aria-modal="true" aria-label="${esc(p.name)}">
        <header class="ds-head"><div class="kn-cover small"><b>${esc(p.name.slice(0, 2))}</b></div>
          <div class="ds-title"><h2>${esc(p.name)}</h2>
            <span>${esc(KIND[p.kind])} · ${esc(p.status)}${p.description ? ' · ' + esc(p.description) : ''}${p.hoursPerDay ? ` · ${esc(p.workStart)}–${esc(p.workEnd)}` : ''}</span></div>
          ${p.status === 'Active' ? (p.running ? '<button class="btn primary" data-act="timer.stop">■ Stop timer</button>'
            : `<button class="btn primary" data-act="timer.start" data-id="${esc(p.id)}">▶ Start timer</button>`) : ''}
          <button class="btn small" data-act="project.edit">${S.projectEdit ? 'Close edit' : 'Edit'}</button>
          <button class="btn icon" data-act="project.close" aria-label="Close" title="Close (Esc)">×</button></header>
        ${S.projectEdit ? projectForm(p) : ''}
        <div class="kn-stats4">${stat('Today', `${esc(fmtMin(p.minutesToday))}${p.hoursPerDay && s.projects.hours.workdayToday ? `<small> / ${p.hoursPerDay} h</small>` : ''}`)}
          ${stat('This week', `${hrs(p.weekMinutes)}<small>${target ? ` / ${p.weeklyHours}` : ''} h</small>`)}
          ${stat('Total', `${hrs(p.totalMinutes)}<small> h</small>`)}${stat('Deadline', p.deadline ? deadlineText(p) : '—')}</div>
        <div class="kn-chart"><span class="lbl">Log time <em>by hand, for time the timer didn’t catch</em></span>
          ${S.custom === 'panel' ? customForm(s, p.id) : ''}
          <div class="kn-sched">${S.custom === 'panel' ? '' : '<button class="btn small primary" data-act="custom.open" data-v="panel">+ Custom time</button>'}${[-15, 15, 30, 60].map((m) => `<button class="btn small" data-act="project.log" data-id="${esc(p.id)}" data-v="${m}">${m < 0 ? '−15 min' : '+' + fmtMin(m)}</button>`).join('')}
            ${editBox('pl-note', '', `maxlength="500" placeholder="What you did (optional), Enter logs 30 min" data-enter="project.lognote" data-id="${esc(p.id)}" style="flex:1;min-width:200px"`)}</div></div>
        <div class="kn-chart"><span class="lbl">Notes <em>${p.openNotes} open · they show on the Today tab’s Notes too</em></span>
          <div class="pj-notes">${notes || '<div class="empty">No notes on this project yet.</div>'}</div>
          <div class="kn-sched">${editBox('pn-new', '', `maxlength="500" placeholder="Add a note to ${esc(p.name)}, press Enter" data-enter="project.note" data-id="${esc(p.id)}" style="flex:1;min-width:200px"`)}${link}</div></div>
        <div class="kn-chart"><span class="lbl">On the calendar <em>${esc(p.schedule)}${p.time ? ` · ${p.minutes} min` : ''}</em></span>
          <div class="kn-sched">${pills}<label>Time <input class="field small" type="time" data-key="ps-time" data-change="project.time" data-id="${esc(p.id)}" value="${esc(p.time || '')}"></label>
            <label>Minutes <input class="field small" type="number" min="15" max="600" step="15" data-key="ps-min" data-change="project.time" data-id="${esc(p.id)}" value="${p.minutes}" style="width:76px"></label>
            ${p.time ? `<button class="btn small" data-act="project.uncal" data-id="${esc(p.id)}">Take off the calendar</button>` : ''}</div>
          <div class="muted">Blocks show on the Week calendar when it is set to “+ Projects” or “Everything”.</div></div>
        <div class="kn-chart"><span class="lbl">Time logged</span>
          ${recent ? `<ul class="kn-recent">${recent}</ul>` : '<div class="empty">No time logged yet. Start the timer, or log time above.</div>'}</div>
        <div class="kn-panelfoot"><button class="btn${del ? ' danger' : ''}" data-act="project.delete" data-id="${esc(p.id)}">${del ? 'Click again to delete' : 'Delete project'}</button></div>
      </section>`;
  }

  // ---- settings, opened from the gear in the top bar --------------------------------------------
  // The page only shows and asks: the app checks every value and applies it the way the tray menu does.
  // The Notion token never comes here: the app reads it from the clipboard itself.

  const FACE = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><circle cx="12" cy="12" r="9"/><path d="M8.5 14.5a4.5 4.5 0 0 0 7 0M9 9.5h.01M15 9.5h.01"/></svg>';
  const SETTINGS_GROUPS = [['reminders', 'Reminders', ICON.drop], ['character', 'Character', FACE], ['meetings', 'Meetings', ICON.cal],
    ['notion', 'Notion', '<b aria-hidden="true">N</b>'], ['app', 'App', ICON.grid]];

  function settingsPanel(s, entering) {
    if (!S.settings) return '';
    const nav = SETTINGS_GROUPS.map(([id, name, icon]) => `<button class="sp-group${S.settings === id ? ' on' : ''}" data-act="settings.group" data-v="${id}"
        aria-current="${S.settings === id}"><span class="chip" aria-hidden="true">${icon}</span>${name}</button>`).join('');
    const p = s.settingsPage || {};
    const body = S.settings === 'notion' ? notionSettings(s.notion)
      : S.settings === 'character' ? characterSettings(p.character, s.look)
      : S.settings === 'meetings' ? meetingSettings(p.meetings)
      : S.settings === 'app' ? appSettings(p.app)
      : reminderSettings(p.reminders);
    return `<div class="ds-back${entering ? ' enter' : ''}" data-act="settings.close"></div>
      <section class="card ds sp${entering ? ' enter' : ''}" role="dialog" aria-modal="true" aria-label="Settings">
        <nav class="sp-nav" aria-label="Settings groups"><h2>Settings</h2>${nav}</nav>
        <div class="sp-body" data-scroll="settings">${body}</div></section>`;
  }

  const spHead = (title, text) => `<div class="sp-head"><div><h3>${title}</h3><p>${text}</p></div>
      <button class="btn icon" data-act="settings.close" aria-label="Close settings" title="Close (Esc)">×</button></div>`;
  const spRow = (title, text, control) => `<div class="sp-row"><div class="sp-text"><b>${title}</b>${text}</div>${control}</div>`;
  const spNote = (text) => `<span>${text}</span>`;
  const spStatus = (text, good) => `<span class="sp-status"><i class="${good ? 'on' : ''}"></i>${esc(text)}</span>`;
  const spSwitch = (key, on, label, disabled) => `<button class="sp-sw${on ? ' on' : ''}" role="switch" aria-checked="${on}" aria-label="${label}"
      data-act="setting" data-k="${key}" data-on="${!on}"${disabled ? ' disabled' : ''}></button>`;
  const spWords = (key, value, list, label) => `<div class="seg" role="group" aria-label="${label}">${list.map((t) =>
      `<button class="${t === value ? 'on' : ''}" aria-pressed="${t === value}" data-act="setting" data-k="${key}" data-t="${esc(t)}">${esc(t)}</button>`).join('')}</div>`;
  const spButton = (action, label, primary) => `<button class="btn${primary ? ' primary' : ''}" data-act="setting.do" data-v="${action}">${label}</button>`;
  const spChoices = (key, value, list, label, name) => `<div class="seg" role="group" aria-label="${label}">${list.map((n) =>
      `<button class="${n === value ? 'on' : ''}" aria-pressed="${n === value}" data-act="setting" data-k="${key}" data-n="${n}">${name(n)}</button>`).join('')}</div>`;

  function reminderSettings(r) {
    if (!r) return spHead('Reminders', 'Not available right now.');
    return spHead('Reminders', 'When Chaathan walks in to remind you, and when he stays away.') +
      `<div class="sp-lbl">Water</div>` +
      spRow('Water reminder', spNote('Chaathan brings you a glass at regular times.'), spSwitch('water', r.water, 'Water reminder')) +
      spRow('Remind me every', spStatus(r.status, r.water && !r.paused), spChoices('every', r.every, r.intervals, 'Remind me every', (n) => `${n} min`)) +
      spRow('Pause reminders', spNote(r.paused ? 'Paused: Chaathan stays away until then.' : 'Quiet for an hour, then back as usual.'),
        `<button class="btn" data-act="setting.do" data-v="pause">${r.paused ? 'Resume reminders' : 'Pause for 1 hour'}</button>`) +
      `<div class="sp-lbl">Calls and battery</div>` +
      spRow('Wait while I\'m on a call', spNote('Teams, Google Meet, Zoom and the like: he waits while one of them has the microphone.'),
        spSwitch('calls', r.quietDuringCalls, 'Wait while I am on a call')) +
      spRow('Battery alert', spNote('For your Bluetooth devices.'), spChoices('battery', r.batteryAlert, r.batteryAlerts, 'Battery alert', (n) => n === 0 ? 'Off' : `${n}%`));
  }

  function characterSettings(c, look) {
    if (!c) return spHead('Character', 'Not available right now.');
    const options = c.characters.map((n) => `<option value="${esc(n)}"${n === c.character ? ' selected' : ''}>${esc(n)}</option>`).join('');
    return spHead('Character', 'Who walks in, from where, and how he behaves.') +
      `<div class="sp-lbl">You</div>` +
      spRow('Your name', spNote('How Chaathan greets you on the dashboard.'),
        `<div class="sp-btns"><input class="field" data-key="sp-name" data-enter="profile" maxlength="40" value="${esc((look && look.profileName) || '')}"
          aria-label="Your name" placeholder="Your name" style="width:180px">
        <button class="btn" data-act="profile.save">Save</button></div>`) +
      `<div class="sp-lbl">Him</div>` +
      spRow('Character', spNote(c.presenting ? 'He is on screen now: change him once he has walked off.' : 'From the Characters folder and your own.'),
        `<select class="field" data-change="setting.text" data-k="character" aria-label="Character"${c.presenting ? ' disabled' : ''}>${options}</select>`) +
      spRow('Comes from', spNote('The side of the screen he walks in from.'), spWords('side', c.comeFrom, c.sides, 'Comes from')) +
      spRow('Stops at', spNote('How far from the edge he stops.'), spChoices('stop', c.stopAt, c.stopPercents, 'Stops at', (n) => `${n}%`)) +
      spRow('Size', spNote('How big he is drawn.'), spWords('size', c.size, c.sizes, 'Size')) +
      `<div class="sp-lbl">Sound and voice</div>` +
      spRow('Sound', spNote('His sounds as he comes and goes.'), spSwitch('sound', c.sound, 'Sound')) +
      spRow('Answer by voice', spNote('Answer him out loud (“yes”, “next time”, “join”) while his bubble waits.'), spSwitch('voice', c.voiceAnswers, 'Answer by voice')) +
      spRow('Listen for “Chaathan dashboard”', spNote('Keeps the microphone open (offline) for these two words. Off unless you turn it on.'),
        spSwitch('wake', c.wakeWord, 'Listen for Chaathan dashboard')) +
      `<div class="sp-lbl">Privacy</div>` +
      spRow('Hide me from screen sharing', spNote('Screen sharing, screenshots and recordings leave him out. Turn off to record him.'),
        spSwitch('hideCapture', c.hideFromScreenShare, 'Hide me from screen sharing')) +
      spRow('My characters', spNote('Put your own character files here.'), spButton('charactersFolder', 'Open folder'));
  }

  function meetingSettings(m) {
    if (!m) return spHead('Meetings', 'Not available right now.');
    const status = { setup: 'Google Calendar is not set up', signedOut: 'Not signed in', signingIn: 'Signing in…' }[m.state]
      || (m.account ? `Signed in as ${m.account}` : 'Signed in');
    const account = m.state === 'setup' ? spButton('meetingsAccount', 'Set up…', true)
      : m.state === 'signedOut' ? spButton('meetingsAccount', 'Sign in to Google', true)
      : spButton('meetingsAccount', 'Manage account…');
    return spHead('Meetings', 'Your Google Calendar, read only: reminders before meetings and a morning agenda.') +
      `<div class="sp-lbl">Calendar</div>` +
      spRow('Google Calendar', spStatus(status, m.state === 'ready'), `<div class="sp-btns">${spButton('meetings', 'Show meetings')}${account}</div>`) +
      `<div class="sp-lbl">Reminders</div>` +
      spRow('Remind me', spNote('Before each meeting.'), spChoices('meetLead', m.lead, m.leads, 'Remind me before a meeting', (n) => n === 0 ? 'Off' : `${n} min`)) +
      spRow('Nudge again when it starts', spNote('He comes back, running, as the meeting starts if you haven’t joined.'), spSwitch('meetNudge', m.nudge, 'Nudge again when it starts')) +
      spRow('Windows notification', spNote('A Windows notification too. It comes even while Chaathan is paused.'), spSwitch('meetToast', m.toast, 'Windows notification')) +
      spRow('Morning agenda', spNote('Once each morning, he tells you what’s on today.'), spSwitch('meetAgenda', m.agenda, 'Morning agenda'));
  }

  function appSettings(a) {
    if (!a) return spHead('App', 'Not available right now.');
    return spHead('App', 'Chaathan on this PC.') +
      `<div class="sp-lbl">Look</div>` +
      spRow('Speech bubbles', spNote('The colours of his speech bubbles. The dashboard’s own theme is in the top bar.'),
        spWords('bubbles', a.bubbleTheme, a.bubbleThemes, 'Speech bubbles')) +
      spRow('Vitals widget', spNote('Your PC’s CPU and memory use in a small desktop widget.'), spSwitch('vitals', a.vitals, 'Vitals widget')) +
      spRow('Side tab', spNote('A tab on the right edge of the screen: click for the dashboard, right-click for quick actions. It hides during full-screen apps and calls.'),
        spSwitch('sideTab', !!a.sideTab, 'Side tab')) +
      `<div class="sp-lbl">Windows</div>` +
      spRow('Start with Windows', spNote('Chaathan starts when you sign in.'), spSwitch('startup', a.startWithWindows, 'Start with Windows')) +
      spRow('Dashboard hotkey', a.hotkeyProblem ? spStatus(`Not set: ${a.hotkeyProblem}`, false) : spNote('Opens the dashboard from anywhere. Change it in settings.json.'),
        `<span class="sp-key">${esc(a.hotkey || 'None')}</span>`) +
      spRow('Bluetooth devices', spNote('Your connected Bluetooth devices, with their battery and status.'), spButton('bluetooth', 'Open…')) +
      spRow('Settings folder', spNote('Your settings, journal and logs.'), spButton('settingsFolder', 'Open folder'));
  }

  function notionSettings(n) {
    const on = !!(n && n.connected), forget = S.confirm === 'notion-forget';
    const token = on
      ? `<div class="sp-btns"><button class="btn" data-act="setting.do" data-v="notionToken">Replace token</button>
          <button class="btn danger" data-act="notion.forget">${forget ? 'Click again to forget' : 'Forget token'}</button></div>`
      : `<button class="btn primary" data-act="setting.do" data-v="notionToken">Use token from clipboard</button>`;
    return spHead('Notion', 'Notes, books, courses and projects sync both ways with your Chaathan page in Notion.') +
      `<div class="sp-lbl">Connection</div>` +
      spRow('Status', spStatus(n ? (on ? 'Connected · ' : '') + n.status : 'Not connected', on),
        `<button class="btn" data-act="notion.sync"${on && !n.syncing ? '' : ' disabled'}>${n && n.syncing ? 'Syncing…' : 'Sync now'}</button>`) +
      spRow('Token', spNote(on ? 'Kept encrypted on this PC with your Windows sign-in. The dashboard never sees it.'
        : 'Copy your connection\'s token (it starts with ntn_), then click the button. The app reads it from the clipboard and keeps it encrypted.'), token) +
      spRow('Sync automatically', spNote('A few seconds after a change, and every 5 minutes for edits made in Notion.'),
        spSwitch('notionAuto', !!(n && n.auto), 'Sync automatically', !on)) +
      `<div class="sp-lbl">Set up on a new PC</div>
      <ol class="sp-steps">
        <li>In Notion: Developer tools → <b>New connection</b> (Internal), named Chaathan Sync, with read, update and insert.</li>
        <li>On the Chaathan page: ••• → <b>Connections</b> → add Chaathan Sync.</li>
        <li>Copy the connection's token (it starts with <b>ntn_</b>).</li>
        <li>Click <b>${on ? 'Replace token' : 'Use token from clipboard'}</b> above.</li></ol>`;
  }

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
           <div class="ds-sub">${d.bed || d.wake ? `${esc(d.bed || '–')} → ${esc(d.wake || '–')} · ` : ''}goal ${hours(d.sleepGoal)} h</div>`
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
      off: none('Connect Google Calendar in Settings: Meetings, to see meetings here.'),
      loading: none('Reading your calendar…'),
    }[d.meetingsState] ?? (d.meetings.length
      ? `<ul class="ds-list ds-meet">${d.meetings.map((m) => `<li><b>${esc(m.time)}</b><span>${esc(m.subject)}${m.where ? `<em>${esc(m.where)}</em>` : ''}</span></li>`).join('')}</ul>`
      : none('No meetings'));
    tiles.push(tile('cal', 'Meetings', meetings, d.isFuture ? ' wide' : ''));

    if (!d.isFuture) {
      const notes = [...d.notesDone.map((t) => `<li class="done"><span class="ds-tick">${ICON.tick}</span>${esc(t)}</li>`),
        ...d.notesAdded.filter((t) => !d.notesDone.includes(t)).map((t) => `<li><span class="ds-tick add">+</span>${esc(t)}</li>`)];
      tiles.push(tile('list', 'Notes', notes.length ? `<ul class="ds-list">${notes.join('')}</ul>` : none('Nothing added or ticked off')));

      const projects = d.projects || [], spent = projects.reduce((a, p) => a + p.minutes, 0);
      tiles.push(tile('grid', 'Projects and learning', spent || d.studyMinutes
        ? `<div class="ds-big">${(Math.round((spent + d.studyMinutes) / 6) / 10)}<small> h</small></div>
           ${projects.map((p) => `<div class="ds-book"><i style="background:${colorOf(p)}"></i><span>${esc(p.name)}</span><b>${esc(fmtMin(p.minutes))}</b></div>`).join('')}
           ${d.studyMinutes ? `<div class="ds-book"><i style="background:var(--accent)"></i><span>Learning</span><b>${esc(fmtMin(d.studyMinutes))}</b></div>` : ''}`
        : none('No time logged')));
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

  function weekLegend(s) {
    const shows = s.projects ? s.projects.calendarShows : 'meetings';
    const parts = ['Bright: Google Calendar', 'plain: habits with a time'];
    if (shows === 'learning' || shows === 'all') parts.push('striped: learning');
    if (shows === 'projects' || shows === 'all') parts.push('coloured: projects', 'shaded: working hours');
    return parts.join(' · ');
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
    const tabList = tabs().map((t) =>
      `<button class="tab" role="tab" aria-selected="${S.tab === t}" data-act="tab" data-v="${t}" draggable="true"
        title="Drag to reorder">${cap(t)}</button>`).join('');
    let tools;
    if (S.edit) {
      const hidden = s.widgets.filter((w) => w.tab === S.tab && !w.visible);
      tools = `<div class="panel"><span class="lbl">Hidden</span>${hidden.map((w) =>
        `<button class="btn small" data-act="show" data-id="${w.id}">+ ${esc(w.label)}</button>`).join('') || '<span class="muted">none: − hides a widget</span>'}</div>`;
    } else {
      const glass = l.theme === 'glass';
      tools = `<div class="panel look"><select class="theme" data-change="theme" aria-label="Theme">${l.themes.map((t) =>
        `<option value="${t}"${t === l.theme ? ' selected' : ''}>${cap(t)}</option>`).join('')}</select>
        ${glass ? `<span class="sep"></span><label>SHADE <input type="range" min="0" max="100" value="${l.shade}" data-slider="shade" aria-label="Glass shade, clear to dark"></label>
        <label>COLOUR <input type="range" min="0" max="359" value="${l.hue}" data-slider="hue" aria-label="Background colour"></label>` : ''}</div>`;
    }
    return `<div class="brand"><span class="dot"></span><span class="lbl">Chaathan’s planner</span>
        ${S.edit ? '<span class="hint">Drag to rearrange · drag a corner to resize · − to hide</span>' : ''}</div>
      <nav class="tabs" aria-label="Pages"><div class="tabs-in" role="tablist">${tabList}</div></nav>
      <div class="tools">${tools}
        <button class="btn edit${S.edit ? ' primary' : ''}" data-act="editmode"${S.edit ? '' : ' title="Edit widgets" aria-label="Edit widgets"'}>${S.edit ? 'Done' : `${ICON.pen}<span class="txt">Edit widgets</span>`}</button>
        ${notionButton(s.notion)}
        <button class="btn icon" data-act="chaathan.call" aria-label="Call Chaathan now" title="Call Chaathan now">${FACE}</button>
        <button class="btn icon${S.settings ? ' primary' : ''}" data-act="settings.open" aria-label="Settings" title="Settings">${ICON.gear}</button>
        <span class="who"><span class="clock">${esc(s.clock)}</span></span>
        <div class="winbtns">
          ${S.win.screens > 1 ? `<button class="btn icon" data-act="win" data-v="screen" aria-label="Move to the next screen" title="Next screen">${ICON.screen}</button>` : ''}
          <button class="btn icon" data-act="win" data-v="min" aria-label="Minimise" title="Minimise">${ICON.min}</button>
          <button class="btn icon" data-act="win" data-v="toggle" aria-label="${S.win.floating ? 'Full screen' : 'Float in a window'}"
            title="${S.win.floating ? 'Full screen (or double-click the bar)' : 'Float in a window (or drag the bar)'}">${S.win.floating ? ICON.full : ICON.float}</button>
          <button class="btn icon" data-act="close" aria-label="Close dashboard" title="Close (Esc)">×</button></div></div>`;
  }

  // Sync with Notion now; shown once a token is kept (Settings › Notion › Use token from clipboard).
  function notionButton(n) {
    if (!n || !n.connected) return '';
    const label = n.syncing ? 'Syncing with Notion…' : `Sync with Notion now · ${n.status}`;
    return `<button class="btn icon sync${n.syncing ? ' busy' : ''}" data-act="notion.sync" aria-label="${esc(label)}" title="${esc(label)}"
      ${n.syncing ? 'aria-busy="true" disabled' : ''}>${ICON.sync}</button>`;
  }

  function grid() {
    const list = S.snap.widgets.filter((w) => w.tab === S.tab && w.visible).sort((a, b) => a.order - b.order);
    if (!list.length) return `<div class="slot" style="grid-column:1 / -1"><section class="card"><div class="empty">Every widget on this page is hidden. Choose Edit widgets, then + to bring one back.</div></section></div>`;
    const boxes = pack(list, S.cols || 4);
    return list.map((w, k) => {
      const b = boxes[k], resizing = S.resize && S.resize.id === w.id;
      const label = resizing ? `${w.label} · ${w.size.replace('x', '×')}` : w.label;
      const edit = S.edit ? `<div class="cover"></div><span class="tag">${esc(label)}</span>
        <button class="minus" data-act="hide" data-id="${w.id}" aria-label="Hide ${esc(w.label)}">−</button>
        <div class="edits"><button data-act="move" data-id="${w.id}" data-v="-1" aria-label="Move ${esc(w.label)} earlier">‹</button>
          <button data-act="move" data-id="${w.id}" data-v="1" aria-label="Move ${esc(w.label)} later">›</button>
          ${w.sizes.length > 1 ? `<button data-act="size" data-id="${w.id}" aria-label="Resize ${esc(w.label)}">${ICON.resize}${SIZE_NAMES[w.size] || ''} ${w.size.replace('x', '×')}</button>` : ''}</div>
        <span class="grip" title="Drag to resize" aria-hidden="true">${ICON.grip}</span>` : '';
      // The widget draws for the room it really has, which can be more than its size after filling.
      const shown = { ...w, size: `${b.w}x${b.h}`, cols: b.w, rows: b.h };
      let body;
      try { body = W[w.id](S.snap, shown); } catch (e) { body = `<section class="card"><div class="empty">This widget couldn’t be shown.</div></section>`; }
      return `<div class="slot${resizing ? ' resizing' : ''}" data-id="${w.id}" data-c="${b.w}" data-r="${b.h}" draggable="${S.edit}"
        style="grid-column:${b.x + 1} / span ${b.w};grid-row:${b.y + 1} / span ${b.h}">${body}${edit}</div>`;
    }).join('');
  }

  const sizeOf = (w) => { const [c, r] = String(w.size).split('x').map(Number); return [c || 1, r || 1]; };

  // Where each widget goes. In order, each takes the first place it fits, as CSS's "dense" packing
  // would, so a small widget later on can go into a gap earlier. A widget wider than the grid takes
  // the whole row. Then nothing is left empty that a neighbour can fill: a hole goes to the widget on
  // its left (it grows right), else the one above (grows down), else the one on its right (grows
  // left), else the one below (grows up). The widget last resized by hand (S.pinId) only grows when no
  // other neighbour can, so making it smaller gives its room to the others.
  function pack(list, cols) {
    const cells = [];
    const row = (y) => { while (cells.length <= y) cells.push(new Array(cols).fill(-1)); return cells[y]; };
    const free = (x, y, w, h) => {
      for (let j = y; j < y + h; j++) for (let i = x; i < x + w; i++) if (row(j)[i] !== -1) return false;
      return true;
    };
    const mark = (x, y, w, h, k) => { for (let j = y; j < y + h; j++) for (let i = x; i < x + w; i++) row(j)[i] = k; };
    const boxes = list.map((w, k) => {
      const [c, r] = sizeOf(w), wide = Math.min(c, cols);
      for (let y = 0; y < 1000; y++) {
        for (let x = 0; x + wide <= cols; x++) {
          if (free(x, y, wide, r)) { mark(x, y, wide, r, k); return { x, y, w: wide, h: r }; }
        }
      }
      return { x: 0, y: 0, w: wide, h: r }; // not reached: there is always room further down
    });
    const height = Math.max(0, ...boxes.map((b) => b.y + b.h));
    const at = (x, y) => (x < 0 || x >= cols || y < 0 || y >= height ? -2 : row(y)[x]);
    // The strip a widget takes when it grows one cell in a direction, and how its box changes.
    const GROW = {
      right: (b) => [b.x + b.w, b.y, 1, b.h, () => { b.w++; }],
      down: (b) => [b.x, b.y + b.h, b.w, 1, () => { b.h++; }],
      left: (b) => [b.x - 1, b.y, 1, b.h, () => { b.x--; b.w++; }],
      up: (b) => [b.x, b.y - 1, b.w, 1, () => { b.y--; b.h++; }],
    };
    const grow = (k, dir) => {
      const [x, y, w, h, apply] = GROW[dir](boxes[k]);
      if (x < 0 || y < 0 || x + w > cols || y + h > height || !free(x, y, w, h)) return false;
      mark(x, y, w, h, k);
      apply();
      return true;
    };
    for (let changed = true; changed;) {
      changed = false;
      for (let y = 0; y < height; y++) {
        for (let x = 0; x < cols; x++) {
          if (row(y)[x] !== -1) continue;
          const near = [[at(x - 1, y), 'right'], [at(x, y - 1), 'down'], [at(x + 1, y), 'left'], [at(x, y + 1), 'up']].filter(([k]) => k >= 0);
          const pinned = ([k]) => list[k].id === S.pinId;
          const tries = near.filter((n) => !pinned(n)).concat(near.filter(pinned));
          if (tries.some(([k, dir]) => grow(k, dir))) changed = true;
        }
      }
    }
    return boxes;
  }

  // The grid reflows with the window: as many columns as fit (one to four).
  const MIN_COL = 260;
  function columnsFor(width) {
    const gap = parseFloat(getComputedStyle(document.documentElement).getPropertyValue('--gap')) || 16;
    return clamp(Math.floor((width + gap) / (MIN_COL + gap)), 1, 4);
  }
  function gridWidth() {
    const g = $('grid');
    return g && g.clientWidth ? g.clientWidth - 24 : window.innerWidth - 48; // less the grid's own padding
  }
  /** Sets the column count for the window's width; true when it changed, so the widgets need packing again. */
  function fitGrid() {
    const g = $('grid'), w = gridWidth();
    if (!g || w <= 0) return false; // minimised: keep the layout it had
    const cols = columnsFor(w);
    g.style.setProperty('--cols', cols);
    g.dataset.cols = cols;
    if (cols === S.cols) return false;
    S.cols = cols;
    return true;
  }
  // The top bar. When the tabs don't all fit they scroll sideways: the strip keeps where it was
  // scrolled across a redraw, keeps the open tab in view, and fades out at an edge with more
  // tabs past it instead of cutting a tab off.
  function drawTop() {
    const was = document.querySelector('.tabs-in'), x = was ? was.scrollLeft : 0;
    $('top').innerHTML = top();
    const strip = document.querySelector('.tabs-in');
    if (!strip) return;
    strip.scrollLeft = x;
    const on = strip.querySelector('[aria-selected="true"]');
    if (on) {
      const a = on.offsetLeft - strip.offsetLeft, b = a + on.offsetWidth;
      if (a < strip.scrollLeft) strip.scrollLeft = a - 24;
      else if (b > strip.scrollLeft + strip.clientWidth) strip.scrollLeft = b - strip.clientWidth + 24;
    }
    fadeTabs();
  }
  function fadeTabs() {
    const strip = document.querySelector('.tabs-in');
    if (!strip) return;
    const end = strip.scrollWidth - strip.clientWidth;
    strip.classList.toggle('fade-l', strip.scrollLeft > 1);
    strip.classList.toggle('fade-r', strip.scrollLeft < end - 1);
  }
  document.addEventListener('scroll', (e) => {
    if (e.target.classList && e.target.classList.contains('tabs-in')) fadeTabs();
  }, true);

  let fitQueued = false;
  window.addEventListener('resize', () => {
    if (fitQueued) return;
    fitQueued = true;
    requestAnimationFrame(() => { fitQueued = false; fadeTabs(); if (fitGrid() && S.snap && !S.resize) render(); });
  });

  function render() {
    if (!S.snap) return;
    // Keep what you were typing and where lists were scrolled across a redraw.
    const a = document.activeElement, key = a && a.dataset ? a.dataset.key : null;
    const typing = key ? { key, value: a.value, start: a.selectionStart, end: a.selectionEnd } : null;
    // Every field changed by hand, not only the one with the cursor (forms have several).
    const kept = {};
    document.querySelectorAll('input[data-key], textarea[data-key]').forEach((f) => { if (f.type !== 'radio' && f.value !== f.defaultValue) kept[f.dataset.key] = f.value; });
    const scrolls = {};
    document.querySelectorAll('[data-scroll]').forEach((el) => { scrolls[el.dataset.scroll] = el.scrollTop; });
    const gridTop = $('grid').scrollTop;

    look();
    document.body.classList.toggle('editing', S.edit);
    drawTop();
    fitGrid();
    $('grid').innerHTML = grid();
    const hadDay = !!$('day').firstChild;
    $('day').innerHTML = daySheet(S.snap.day, !hadDay); // it comes in once, not on every redraw
    document.body.classList.toggle('day-open', !!S.snap.day);
    if (S.snap.day && !hadDay) { const x = $('day').querySelector('[data-act="day.close"].btn'); if (x) x.focus(); }
    const hadCourse = !!$('course').firstChild;
    $('course').innerHTML = coursePanel(S.snap, !hadCourse);
    document.body.classList.toggle('course-open', !!S.courseId);
    if (S.courseId && !hadCourse) { const x = $('course').querySelector('[data-act="course.close"].btn'); if (x) x.focus(); }
    const hadProject = !!$('project').firstChild;
    $('project').innerHTML = projectPanel(S.snap, !hadProject);
    document.body.classList.toggle('project-open', !!S.projectId);
    if (S.projectId && !hadProject) { const x = $('project').querySelector('[data-act="project.close"].btn'); if (x) x.focus(); }
    const hadSettings = !!$('settings').firstChild;
    $('settings').innerHTML = settingsPanel(S.snap, !hadSettings);
    document.body.classList.toggle('settings-open', !!S.settings);
    if (S.settings && !hadSettings) { const x = $('settings').querySelector('[data-act="settings.close"].btn'); if (x) x.focus(); }
    S.daySlide = null;
    // The water starts where it was and eases to its new level.
    document.querySelectorAll('.wv[data-to]').forEach((g) => {
      void g.getBoundingClientRect(); // commit the starting level first, so the change transitions
      g.style.transform = `translateY(${g.dataset.to}px)`;
    });

    $('grid').scrollTop = gridTop;
    document.querySelectorAll('[data-scroll]').forEach((el) => { el.scrollTop = scrolls[el.dataset.scroll] || 0; });
    Object.entries(kept).forEach(([k, v]) => {
      const f = k !== S.clearKey && document.querySelector(`input[data-key="${k}"], textarea[data-key="${k}"]`);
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
    hero: (d) => { heroStep(Number(d.v)); render(); },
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
    'habit.toggle': (d) => post('habit.toggle', d.v ? { id: d.id, date: d.v } : { id: d.id }),
    'habit.delete': (d) => { S.editing = null; S.habitDays = null; post('habit.delete', { id: d.id }); },
    'habit.dayset': (d) => {
      const h = S.snap.habits.find((x) => 'habit-' + x.id === S.editing); if (!h) return;
      const v = Number(d.v), now = S.habitDays || h.days;
      const next = now.includes(v) ? now.filter((x) => x !== v) : [...now, v];
      if (next.length) { S.habitDays = next; render(); } // it needs at least one day
    },
    'habit.save': (d) => {
      post('habit.rename', { id: d.id, name: val('habit-name') });
      post('habit.time', { id: d.id, at: val('habit-at') });
      if (S.habitDays) post('habit.days', { id: d.id, days: S.habitDays });
      S.editing = null; S.habitDays = null; render();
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
    'course.open': (d) => { S.courseId = d.id; S.courseEdit = false; S.confirm = null; render(); },
    'course.close': () => { S.courseId = null; S.courseEdit = false; S.confirm = null; render(); },
    'course.new': () => { S.tab = 'knowledge'; const f = document.querySelector('[data-key="course-new"]'); if (f) f.focus(); else { S.courseNew = true; render(); } },
    'course.focus': (d) => {
      const list = S.snap.knowledge.courses, at = list.findIndex((c) => c.id === S.focusId);
      S.focusId = list[(at + Number(d.v) + list.length) % list.length].id; render();
    },
    'course.minutes': (d) => post('course.minutes', { id: d.id, delta: Number(d.v) }),
    'course.lessons': (d) => post('course.lessons', { id: d.id, delta: Number(d.v) }),
    'session.toggle': (d) => post('session.toggle', { id: d.id }),
    'course.day': (d) => {
      const c = courseById(S.snap, d.id); if (!c) return;
      const v = Number(d.v), days = c.days.includes(v) ? c.days.filter((x) => x !== v) : [...c.days, v];
      post('course.schedule', { id: d.id, days });
    },
    'course.flag': (d) => { const c = courseById(S.snap, d.id); if (c) post('course.schedule', { id: d.id, [d.v]: !c[d.v] }); },
    'course.edit': () => { S.courseEdit = !S.courseEdit; S.cfColor = null; S.focus = S.courseEdit ? 'cf-title' : null; render(); },
    'course.editoff': () => { S.courseEdit = false; render(); },
    'course.color': (d) => {
      S.cfColor = d.v;
      document.querySelectorAll('.kn-swatch').forEach((b) => { const on = b.dataset.v === d.v; b.classList.toggle('on', on); b.setAttribute('aria-pressed', on); });
    },
    'course.save': () => {
      const c = courseById(S.snap, S.courseId), title = val('cf-title').trim();
      if (!c || !title) return;
      const details = { id: c.id, title, shortName: val('cf-short'), monogram: val('cf-mono'), color: S.cfColor || c.color,
        targetDate: val('cf-target'), status: val('cf-status') || c.status };
      if (!(c.syllabus || []).length) Object.assign(details, { lessonsDone: Number(val('cf-done')) || 0, lessonsTotal: Number(val('cf-total')) || 0,
        nextLesson: val('cf-next'), modules: val('cf-modules') });
      post('course.save', details);
      S.courseEdit = false; render();
    },
    'course.delete': (d) => {
      if (S.confirm !== 'course-' + d.id) { S.confirm = 'course-' + d.id; render(); return; }
      S.confirm = null; S.courseId = null;
      post('course.delete', { id: d.id }); render();
    },
    'proj.filter': (d) => { S.projFilter = d.v; render(); },
    'proj.learning': () => { S.projLearning = !showsLearning(S.snap.projects); render(); },
    'project.open': (d) => { S.projectId = d.id; S.projectEdit = false; S.pfColor = null; S.confirm = null; render(); },
    'project.close': () => { if (S.custom === 'panel') S.custom = null; S.projectId = null; S.projectEdit = false; S.confirm = null; render(); },
    'project.edit': () => { S.projectEdit = !S.projectEdit; S.pfColor = null; S.focus = S.projectEdit ? 'pf-name' : null; render(); },
    'project.editoff': () => { S.projectEdit = false; render(); },
    'project.color': (d) => {
      S.pfColor = d.v;
      document.querySelectorAll('.kn-swatch').forEach((b) => { const on = b.dataset.v === d.v; b.classList.toggle('on', on); b.setAttribute('aria-pressed', on); });
    },
    'project.save': () => {
      const p = projectById(S.snap, S.projectId), name = val('pf-name').trim();
      if (!p || !name) return;
      const workStart = val('pf-from'), workEnd = val('pf-to');
      if (!workStart !== !workEnd || (workStart && workEnd <= workStart)) {
        // Shown in place: a redraw would lose the status and kind picked in the form.
        const box = $('pf-error');
        box.textContent = !workStart !== !workEnd ? 'Give both a start and an end, or neither.' : 'The end has to be after the start (on the same day).';
        box.hidden = false;
        return;
      }
      const kind = (document.querySelector('input[name="pf-kind"]:checked') || {}).value || p.kind;
      post('project.save', { id: p.id, name, kind, status: val('pf-status') || p.status, color: S.pfColor || p.color,
        weeklyHours: Number(val('pf-hours')) || 0, deadline: val('pf-deadline'), workStart, workEnd, description: val('pf-desc') });
      S.projectEdit = false; render();
    },
    'project.cleartime': () => {
      ['pf-from', 'pf-to'].forEach((k) => { document.querySelector(`[data-key="${k}"]`).value = ''; });
      $('pf-error').hidden = true;
    },
    'project.delete': (d) => {
      if (S.confirm !== 'project-' + d.id) { S.confirm = 'project-' + d.id; render(); return; }
      S.confirm = null; S.projectId = null;
      post('project.delete', { id: d.id }); render();
    },
    'project.day': (d) => {
      const p = projectById(S.snap, d.id); if (!p) return;
      const v = Number(d.v), days = p.days.includes(v) ? p.days.filter((x) => x !== v) : [...p.days, v];
      post('project.schedule', { id: d.id, days });
    },
    'project.uncal': (d) => post('project.schedule', { id: d.id, time: '' }),
    'project.log': (d) => post('project.log', { id: d.id, minutes: Number(d.v) }),
    'custom.open': (d) => { S.custom = d.v; S.customError = null; S.focus = d.v === 'card' ? 'ct-project' : 'ct-from'; render(); },
    'custom.close': () => { S.custom = null; S.customError = null; render(); },
    'custom.save': () => {
      const box = document.querySelector('.pj-custom'); if (!box) return;
      const id = val('ct-project') || box.dataset.project, from = val('ct-from'), to = val('ct-to');
      const msg = { id, date: val('ct-date') || S.snap.today, note: val('ct-note') };
      if (from || to) {
        if (!from || !to) { S.customError = 'Give both a start and an end, or a number of hours and minutes.'; render(); return; }
        if (to <= from) { S.customError = 'The end has to be after the start (on the same day).'; render(); return; }
        Object.assign(msg, { start: from, end: to });
      } else {
        const minutes = Math.round((Number(val('ct-h')) || 0) * 60 + (Number(val('ct-m')) || 0));
        if (minutes <= 0 || minutes > 1440) { S.customError = 'Give a start and an end, or how long (hours and minutes).'; render(); return; }
        msg.minutes = minutes;
      }
      if (msg.date > S.snap.today) { S.customError = 'Time can’t be logged on a day still to come.'; render(); return; }
      post('project.log', msg);
      S.custom = null; S.customError = null; render();
    },
    'timer.start': (d) => post('timer.start', { id: d.id }),
    'timer.stop': () => post('timer.stop'),
    'note.unlink': (d) => post('note.project', { id: d.id, projectId: '' }),
    'workhours.day': (d) => {
      const h = S.snap.projects.hours, v = Number(d.v);
      post('workhours.set', { days: h.days.includes(v) ? h.days.filter((x) => x !== v) : [...h.days, v] });
    },
    'notion.open': (d) => post('notion.open', { id: d.id }),
    'notion.sync': () => post('notion.sync'),
    'chaathan.call': () => post('chaathan.call'),
    'settings.open': () => { S.settings = S.settings ? null : 'reminders'; S.confirm = null; render(); },
    'settings.close': () => { S.settings = null; S.confirm = null; render(); },
    'settings.group': (d) => { S.settings = d.v; S.confirm = null; render(); },
    setting: (d) => post('setting.set', d.n !== undefined ? { key: d.k, value: Number(d.n) }
      : d.t !== undefined ? { key: d.k, text: d.t } : { key: d.k, on: d.on === 'true' }),
    'profile.save': () => post('profile.set', { name: val('sp-name') }),
    'setting.do': (d) => post('setting.do', { action: d.v }),
    'notion.forget': () => {
      if (S.confirm !== 'notion-forget') { S.confirm = 'notion-forget'; render(); return; }
      S.confirm = null; post('setting.do', { action: 'notionForget' });
    },
    'lesson.state': (d) => post('lesson.state', { id: d.id, state: d.v }),
    'lesson.delete': (d) => post('lesson.delete', { id: d.id }),
    'sec.toggle': (d) => {
      const el = document.querySelector(`[data-act="sec.toggle"][data-v="${CSS.escape(d.v)}"]`);
      S.secOpen[d.v] = !(el && el.getAttribute('aria-expanded') === 'true'); render();
    },
    'syllabus.paste': () => { S.pasteOpen = !S.pasteOpen; S.focus = S.pasteOpen ? 'syl-text' : null; render(); },
    'syllabus.import': (d) => {
      const text = val('syl-text');
      if (!text.trim()) return;
      post('syllabus.import', { courseId: d.id, text });
      S.pasteOpen = false; S.clearKey = 'syl-text'; render();
    },
    'kn.day': (d) => { S.calDay = d.v; render(); },
    'learning.calendar': () => post('learning.calendar', { on: !S.snap.knowledge.inCalendar }),
    area: (d) => post('area.set', { index: Number(d.i), score: Number(d.v) }),
    edit: (d) => { S.editing = d.v; S.habitDays = null; S.focus = { 'goal-water': 'goal-water', 'goal-sleep': 'goal-sleep', 'goal-reading': 'goal-reading', 'sleep-hours': 'sleep-hours', 'book-new': 'bk-title', 'book-edit': 'bk-title' }[d.v] || (d.v.startsWith('habit-') ? 'habit-name' : null); render(); },
    cancel: () => { S.editing = null; S.confirm = null; S.habitDays = null; render(); },
    hide: (d) => setLayout(S.snap.widgets.map((w) => (w.id === d.id ? { ...w, visible: false } : w))),
    show: (d) => setLayout(S.snap.widgets.map((w) => (w.id === d.id ? { ...w, visible: true } : w))),
    move: (d) => move(d.id, Number(d.v)),
    size: (d) => { // steps through the suggested sizes; a dragged size goes back to the first
      S.pinId = d.id;
      setLayout(S.snap.widgets.map((w) => (w.id === d.id ? { ...w, size: w.sizes[(w.sizes.indexOf(w.size) + 1) % w.sizes.length] } : w)));
    },
  };

  const ENTER = {
    profile: (el) => post('profile.set', { name: el.value }),
    'note.add': (el) => { if (el.value.trim()) { post('note.add', { text: el.value }); S.clearKey = el.dataset.key; el.value = ''; } },
    'habit.add': (el) => { if (el.value.trim()) { post('habit.add', { name: el.value }); S.clearKey = el.dataset.key; el.value = ''; } },
    'habit.save': (el) => ACT['habit.save'](el.dataset),
    'area.rename': (el) => { post('area.rename', { index: Number(el.dataset.i), name: el.value }); S.editing = null; render(); },
    'book.save': () => ACT['book.save'](),
    'course.save': () => ACT['course.save'](),
    'project.add': (el) => {
      if (!el.value.trim()) return;
      post('project.add', { name: el.value, kind: S.projFilter === 'personal' ? 'personal' : 'work' });
      S.clearKey = el.dataset.key; el.value = '';
    },
    'project.save': () => ACT['project.save'](),
    'custom.save': () => ACT['custom.save'](),
    'project.note': (el) => {
      if (!el.value.trim()) return;
      post('note.add', { text: el.value, projectId: el.dataset.id });
      S.focus = el.dataset.key; S.clearKey = el.dataset.key; el.value = '';
    },
    'project.lognote': (el) => {
      post('project.log', { id: el.dataset.id, minutes: 30, note: el.value });
      S.focus = el.dataset.key; S.clearKey = el.dataset.key; el.value = '';
    },
    'lesson.add': (el) => {
      if (!el.value.trim()) return;
      post('lesson.add', { courseId: el.dataset.course, section: el.dataset.section, title: el.value });
      S.focus = el.dataset.key; S.clearKey = el.dataset.key; el.value = '';
    },
    'course.add': (el) => {
      const title = el.value.trim();
      if (!title) return;
      S.newCourse = { title, known: new Set(S.snap.knowledge.courses.map((c) => c.id)) }; // open it when it arrives
      post('course.add', { title }); S.clearKey = el.dataset.key; el.value = '';
    },
    'book.page': (el) => {
      if (el.value.trim() === '') return;
      post('book.page', { id: el.dataset.id, page: Number(el.value) });
      S.clearKey = el.dataset.key; el.value = '';
    },
    'sleep.hours': (el) => {
      const v = el.value.trim() === '' ? 0 : Number(el.value);
      if (Number.isFinite(v) && v >= 0 && v <= 24) post('sleep.hours', { hours: v });
      S.editing = null; render();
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
    if (S.snap && S.snap.day && !S.courseId && !S.projectId && !S.settings && (e.key === 'ArrowLeft' || e.key === 'ArrowRight') && !(el.matches && el.matches('input, textarea, select'))) {
      e.preventDefault();
      const to = e.key === 'ArrowLeft' ? S.snap.day.prev : S.snap.day.next;
      if (to) ACT.day({ v: to, dir: e.key === 'ArrowLeft' ? 'prev' : 'next' });
      return;
    }
    if (e.key === 'Escape') {
      e.preventDefault();
      if (S.settings) ACT['settings.close'](); else if (S.custom) ACT['custom.close'](); else if (S.projectId) { if (S.projectEdit) ACT['project.editoff'](); else ACT['project.close'](); } else if (S.courseId) { if (S.courseEdit) ACT['course.editoff'](); else ACT['course.close'](); } else if (S.snap && S.snap.day) ACT['day.close']();
      else if (S.editing) { S.editing = null; render(); } else if (S.edit) { S.edit = false; render(); } else post('close');
      return;
    }
    if (e.key === 'Tab' && e.ctrlKey) {
      e.preventDefault();
      const list = tabs();
      ACT.tab({ v: list[(list.indexOf(S.tab) + (e.shiftKey ? list.length - 1 : 1)) % list.length] });
    }
  });

  document.addEventListener('change', (e) => {
    const el = e.target, what = el.dataset && el.dataset.change;
    if (what === 'theme') post('look.set', { theme: el.value });
    // Bed and wake are saved when you leave the field (below), not on every digit: a save
    // redraws the card and threw the cursor out of the time box mid-typing.
    else if (what === 'calendar.shows') post('calendar.shows', { v: el.value });
    else if (what === 'setting.text') post('setting.set', { key: el.dataset.k, text: el.value });
    else if (what === 'workhours') post('workhours.set', { start: val('wh-start'), end: val('wh-end') });
    else if (what === 'project.time') post('project.schedule', { id: el.dataset.id, time: val('ps-time'), minutes: Number(val('ps-min')) || undefined });
    else if (what === 'note.link') { if (el.value && S.projectId) post('note.project', { id: el.value, projectId: S.projectId }); }
    else if (what === 'course.time') post('course.schedule', { id: el.dataset.id, time: val('cs-time'), minutes: Number(val('cs-min')) || undefined });
    else if (el.dataset && el.dataset.slider) post('look.set', { [el.dataset.slider]: Number(el.value) });
  });

  document.addEventListener('focusout', (e) => {
    const el = e.target;
    if (!el.dataset || el.dataset.change !== 'sleep') return;
    const sl = S.snap && S.snap.sleep, bed = val('bed'), wake = val('wake');
    if (sl && bed === (sl.bed || '') && wake === (sl.wake || '')) return; // nothing changed
    post('sleep.set', { bed, wake });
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

  // the tabs: drag one onto another to put it there
  let dragTab = null;
  const tabAt = (e) => e.target.closest && e.target.closest('.tabs .tab');
  document.addEventListener('dragstart', (e) => {
    const t = tabAt(e);
    if (!t) return;
    dragTab = t.dataset.v;
    e.dataTransfer.effectAllowed = 'move';
    e.dataTransfer.setData('text/plain', dragTab);
    t.classList.add('dragging');
  }, true);
  document.addEventListener('dragover', (e) => {
    const t = dragTab && tabAt(e);
    if (!t) return;
    e.preventDefault();
    e.stopImmediatePropagation();
    document.querySelectorAll('.tab.over').forEach((x) => x !== t && x.classList.remove('over'));
    if (t.dataset.v !== dragTab) t.classList.add('over');
  }, true);
  document.addEventListener('drop', (e) => {
    if (!dragTab) return;
    e.preventDefault();
    e.stopImmediatePropagation();
    const t = tabAt(e), from = dragTab;
    dragTab = null;
    if (!t || t.dataset.v === from) { render(); return; }
    const list = tabs().filter((x) => x !== from);
    const at = list.indexOf(t.dataset.v) + (tabs().indexOf(from) < tabs().indexOf(t.dataset.v) ? 1 : 0);
    list.splice(at, 0, from);
    S.snap.look.tabs = list;
    render();
    post('tabs.order', { tabs: list });
  }, true);
  document.addEventListener('dragend', () => {
    if (!dragTab) return;
    dragTab = null;
    document.querySelectorAll('.tab.dragging, .tab.over').forEach((x) => x.classList.remove('dragging', 'over'));
  }, true);

  document.addEventListener('dragstart', (e) => {
    if (dragTab) return;
    if (S.resize) { e.preventDefault(); return; }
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

  // ---- drag a widget's corner to resize it -----------------------------------------------------
  // The size snaps to whole grid cells as the pointer moves, and the page redraws each time it
  // changes, so the widgets around it make room or fill in as you go. It's saved on letting go.

  document.addEventListener('pointerdown', (e) => {
    const grip = S.edit && e.button === 0 && e.target.closest && e.target.closest('.grip');
    if (!grip) return;
    const slot = grip.closest('.slot'), w = S.snap.widgets.find((x) => x.id === slot.dataset.id);
    if (!w) return;
    e.preventDefault();
    const gap = parseFloat(getComputedStyle($('grid')).columnGap) || 16;
    const box = slot.getBoundingClientRect(), c = Number(slot.dataset.c), r = Number(slot.dataset.r);
    const cols = S.cols || 4;
    S.resize = {
      id: w.id, x: e.clientX, y: e.clientY, c, r, saved: w.size,
      stepX: (box.width + gap) / c, stepY: (box.height + gap) / r,
      minC: Math.min(w.minCols || 1, cols), maxC: Math.max(Math.min(w.maxCols || 4, cols), Math.min(w.minCols || 1, cols)),
      minR: w.minRows || 1, maxR: w.maxRows || 4,
    };
    // Start from the size it is shown at (filling can make that more than its saved size), so it
    // doesn't jump when it stops filling for others.
    w.size = `${clamp(c, S.resize.minC, S.resize.maxC)}x${clamp(r, S.resize.minR, S.resize.maxR)}`;
    S.pinId = w.id;
    document.body.classList.add('sizing');
    render();
  });
  document.addEventListener('pointermove', (e) => {
    const z = S.resize;
    if (!z) return;
    const c = clamp(z.c + Math.round((e.clientX - z.x) / z.stepX), z.minC, z.maxC);
    const r = clamp(z.r + Math.round((e.clientY - z.y) / z.stepY), z.minR, z.maxR);
    const w = S.snap.widgets.find((x) => x.id === z.id);
    if (!w || w.size === `${c}x${r}`) return;
    w.size = `${c}x${r}`;
    render();
  });
  const endResize = () => {
    const z = S.resize;
    if (!z) return;
    S.resize = null;
    document.body.classList.remove('sizing');
    const w = S.snap.widgets.find((x) => x.id === z.id);
    if (w && w.size !== z.saved) setLayout(S.snap.widgets.slice()); // saves it
    else render();
  };
  document.addEventListener('pointerup', endResize);
  document.addEventListener('pointercancel', endResize);
  window.addEventListener('blur', endResize);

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
      if (S.snap) drawTop();
      return;
    }
    if (m && m.type === 'settings') { // the tray's "Settings...": open it, or keep the group already open
      S.settings = S.settings || 'reminders';
      render();
      return;
    }
    if (!m || m.type !== 'snapshot' || !m.data) return;
    S.snap = m.data;
    S.weekOffset = m.data.week.offset;
    if (S.newCourse && m.data.knowledge) {
      const added = m.data.knowledge.courses.find((c) => !S.newCourse.known.has(c.id) && c.title === S.newCourse.title);
      if (added) { S.courseId = added.id; S.courseEdit = false; S.newCourse = null; }
    }
    $('loading').hidden = true;
    render();
  });
  post('ready');
})();
