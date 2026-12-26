# Browser tests

Three to six journeys run in a real browser against the real API and database. They catch what component tests cannot: a request field renamed on one side, a form that drops the API's field errors, a missing CSRF header.

- **When:** a new web app beside an API gets its journeys with its first screen.
- **Which journeys:** the main create, a refusal that shows its reason at the field, a state change (a POST after sign-in, so it carries the CSRF header), and another person's data staying hidden. Add payment or anything whose failure loses money or data. Everything else is a component test.
- **Where:** the web app sits in `web/` beside the API's `dev.ps1`, with the journeys in `web/e2e/`. Copy from `templates/web/`:
  - `playwright.config.example.ts` as `playwright.config.ts`;
  - `proxy.conf.example.mjs` as `proxy.conf.mjs` (Angular; Vite proxies in `vite.config.ts`);
  - `journeys.spec.example.ts` as `e2e/journeys.spec.ts`, rewritten for the project's journeys.
  Add `@playwright/test` as a dev dependency and the script `"e2e": "powershell -NoProfile -ExecutionPolicy Bypass -File ../dev.ps1 start && playwright test"`.
- **How it runs:** `npm run e2e` starts the API on a new throwaway database with the accounts `user` and `admin`, then Playwright starts the dev server. The dev server proxies `/api` to that API, so the browser sees one origin and the sign-in cookies work. `..\dev.ps1 stop` removes both afterwards.
- **Browser:** the config uses the installed Chrome (`channel: 'chrome'`), so a Playwright update downloads nothing. Without Chrome, delete that line and run `npx playwright install chromium`.
- A journey that cannot find a control by its role and label has found an accessibility bug: fix the label, not the selector.
