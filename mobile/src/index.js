// The Worker's entry: the page's files, and /api/ from worker.js. The files are part of the Worker and
// not Cloudflare "static assets", because a Worker with those isn't told about the Access sign-in
// (ctx.access), which worker.js insists on.

import html from '../public/index.html';
import css from '../public/app.css';
import themes from '../public/themes.css';
import app from '../public/app.js';
import theme from '../public/theme.js';
import manifest from '../public/manifest.webmanifest';
import icon180 from '../public/icon-180.png';
import icon512 from '../public/icon-512.png';
import { HEADERS } from './headers.js';
import api from './worker.js';

const FILES = {
  '/': [html, 'text/html; charset=utf-8'],
  '/app.css': [css, 'text/css; charset=utf-8'],
  '/themes.css': [themes, 'text/css; charset=utf-8'],
  '/app.js': [app, 'text/javascript; charset=utf-8'],
  '/theme.js': [theme, 'text/javascript; charset=utf-8'],
  '/manifest.webmanifest': [manifest, 'application/manifest+json'],
  '/icon-180.png': [icon180, 'image/png'],
  '/icon-512.png': [icon512, 'image/png'],
};

export default {
  fetch(request, env, ctx) {
    const { pathname } = new URL(request.url);
    if (pathname.startsWith('/api/')) return api.fetch(request, env, ctx);
    const file = Object.hasOwn(FILES, pathname) ? FILES[pathname] : null;
    if (!file) return new Response('Not found', { status: 404, headers: HEADERS });
    if (request.method !== 'GET' && request.method !== 'HEAD') return new Response('Not allowed', { status: 405, headers: HEADERS });
    return new Response(request.method === 'HEAD' ? null : file[0], { headers: { ...HEADERS, 'content-type': file[1] } });
  },
};
