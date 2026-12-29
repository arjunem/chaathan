// Try the page on this PC with made-up data: `node test/dev.js`, then http://localhost:8787
import { readFile } from 'node:fs/promises';
import { createServer } from 'node:http';
import worker from '../src/worker.js';
import { sample } from './sample.js';

const now = new Date();
const fake = sample(new Date(now - now.getTimezoneOffset() * 60000).toISOString().slice(0, 10));
globalThis.fetch = fake.fetch;
const types = { html: 'text/html', css: 'text/css', js: 'text/javascript', png: 'image/png', webmanifest: 'application/manifest+json' };

createServer(async (req, res) => {
  const url = new URL(req.url, 'http://localhost');
  if (url.pathname.startsWith('/api/')) {
    const chunks = []; for await (const c of req) chunks.push(c);
    const r = await worker.fetch(new Request(url, { method: req.method, headers: req.headers, body: chunks.length ? Buffer.concat(chunks) : undefined }), { NOTION_TOKEN: 'good' }, { access: {} });
    res.writeHead(r.status, Object.fromEntries(r.headers)).end(await r.text());
    return;
  }
  const name = url.pathname === '/' ? 'index.html' : url.pathname.slice(1);
  if (!/^[\w-]+\.\w+$/.test(name)) return res.writeHead(404).end();
  try {
    const csp = (await readFile(new URL('../public/_headers', import.meta.url), 'utf8')).match(/Content-Security-Policy: (.*)/)[1].trim();
    res.writeHead(200, { 'content-type': types[name.split('.').pop()], 'content-security-policy': csp }).end(await readFile(new URL('../public/' + name, import.meta.url)));
  } catch { res.writeHead(404).end(); }
}).listen(Number(process.env.PORT) || 8787, '127.0.0.1', () => console.log('http://localhost:' + (process.env.PORT || 8787)));
