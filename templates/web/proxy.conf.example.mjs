// Angular dev server: /api goes to the API that ..\dev.ps1 started, so the browser sees one origin
// and the sign-in and XSRF-TOKEN cookies work without CORS. Save as proxy.conf.mjs next to package.json.
// Vite (React) does the same in vite.config.ts: server: { proxy: { '/api': <the same address> } }.
import { existsSync, readFileSync } from 'node:fs';

const running = new URL('../.dev/url', import.meta.url);   // dev.ps1 writes the address of the API it started
if (!existsSync(running)) throw new Error('No API is running: run ..\\dev.ps1 start first.');

export default { '/api': { target: readFileSync(running, 'utf8').trim() } };
