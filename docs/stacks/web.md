# Web

House rules for anything a browser calls: the HTTP API contract, sign-in from a browser, security and the frontend. Framework specifics: [Angular](angular.md), [React and Next.js](react.md). Server-side .NET rules: [.NET](dotnet.md).

## API contract

- Paths are plural kebab-case nouns: `/api/orders/{id}`, `/api/purchase-orders`. A use case that is not plain CRUD is a sub-resource named after it: `POST /api/orders/{id}/cancel`.
- JSON in camelCase; enums as strings (`JsonStringEnumConverter`); timestamps as ISO 8601 in UTC (`2026-12-07T08:30:00Z`), calendar dates as `yyyy-MM-dd`.
- Lists return an object, `{ "items": [...], "totalCount": 120 }` or `{ "items": [...], "nextCursor": "..." }`, so fields can be added later. The server enforces a maximum page size.
- IDs are opaque strings to the client. A 64-bit integer goes out as a string: JavaScript numbers lose precision past 2^53.
- The server calculates money and totals; the client displays them.
- Retried writes that create or pay accept an `Idempotency-Key` header ([Integration patterns](../architecture/integration-patterns.md)).
- The OpenAPI document generated from the code is the contract; frontend request and response types follow it.
- Additive changes (new field, new endpoint) are not breaking, and clients ignore unknown fields. Add a version (`/api/v2/...`) only for a breaking change to a client you do not deploy together with the API.

| Outcome | Status |
| --- | --- |
| Created | 201 with `Location` |
| Done, nothing to return | 204 |
| Input invalid | 400 ProblemDetails with `errors` per field |
| Not signed in | 401 |
| Signed in, not allowed | 403; 404 when the record belongs to someone else |
| Not found | 404 |
| Duplicate, stale version, wrong state | 409 |

Errors are ProblemDetails with a stable `code` extension (`Orders.AlreadyCancelled`). Clients branch on `code` and `status`, never on `detail` text. `templates/dotnet/ResultHttp.example.cs` maps results onto these statuses.

## Sign-in from a browser

- Session in an HttpOnly, Secure, `SameSite=Lax` cookie. When the identity provider issues tokens, the backend keeps them (backend-for-frontend) and the browser holds only the cookie. Tokens in `localStorage` or `sessionStorage` are readable by any injected script.
- Cookie sign-in needs CSRF protection on every state-changing request: ASP.NET Core antiforgery with the token sent in a header. The .NET starter does both ([.NET API](../architecture/dotnet-api.md#sign-in)).
- Mobile apps are not browsers: tokens there go in the platform's secure storage.
- Same origin first: serve the SPA from the API's origin, and in development proxy `/api` through the dev server. Then CORS is not needed.
- When CORS is needed, list the exact origins from configuration. `SetIsOriginAllowed(_ => true)` with credentials lets any site call the API as the user.

## Security

Mapped to OWASP Top 10:2025.

- Broken access control (A01): every request is authorized on the server; a hidden button or route guard is UX only. A server that fetches a URL supplied by the user checks it against an allow-list (SSRF).
- Misconfiguration (A02): HTTPS with HSTS in production; a Content-Security-Policy starting from `default-src 'self'`; `X-Content-Type-Options: nosniff`; `frame-ancestors 'none'`. Developer exception pages, Swagger UI and permissive CORS stay in Development.
- Supply chain (A03): commit the lockfile, install with `npm ci` in CI, run `npm audit` and `dotnet list package --vulnerable`. A new package: Ask first in the [Klynt skill](../../skill/engineering-judgment/SKILL.md), section 5.
- Injection (A05): frameworks escape text by default. The holes are raw HTML (`[innerHTML]`, `bypassSecurityTrust*`, `dangerouslySetInnerHTML`) and URLs from users (`javascript:` links). User HTML goes through a sanitizer first.
- Authentication failures (A07): rate-limit sign-in, sign-up and password reset; the same response for an unknown account and a wrong password.
- Exceptional conditions (A10): fail closed. An error inside an authorization, payment or validation check denies the request.
- Uploads: limit the size, check the type from the content, store outside the web root under a generated name.
- Everything shipped to the browser is public: `environment.ts`, `VITE_*` and `NEXT_PUBLIC_*` values hold no secrets.

## Frontend structure

- Folders by feature, mirroring the API's modules: `core/` (interceptors, guards, auth, layout shell), `shared/` (presentational components, pipes, pure utilities, no HTTP), `features/{feature}/`. A feature never imports another feature; code two features need moves to `shared/` or `core/`.
- One API client per feature returns typed data; components never build URLs. The API base URL lives in one place.
- Server state (data from the API, which can go stale) lives in the data layer: `httpResource`, TanStack Query, Server Components. Client state (open dialog, draft, selected tab) lives in the component, or in a feature store when siblings share it. A global store waits until many features write the same state.
- Every async view has loading, empty, error and success states.
- The client validates for fast feedback; the server validates everything again. Map ProblemDetails `errors` onto the matching form fields.

## Quality

- Accessibility, WCAG 2.2 AA: `button` for actions, `a` for navigation, a label for every input, keyboard reach with visible focus, 4.5:1 text contrast, `alt` on images. Check key pages with axe.
- Performance, Core Web Vitals at p75: LCP ≤ 2.5 s, INP ≤ 200 ms, CLS ≤ 0.1. Lazy-load feature routes; give images width and height.
- Tests: Vitest for logic and components; Playwright for the few journeys that must never break ([Browser tests](#browser-tests)). Select elements by role and label (`getByRole`), not CSS classes.

## Browser tests

Three to six journeys run in a real browser against the real API and database. They catch what component tests cannot: a request field renamed on one side, a form that drops the API's field errors, a missing CSRF header.

- **Which journeys:** the main create, a refusal that shows its reason at the field, a state change (a POST after sign-in, so it carries the CSRF header), and another person's data staying hidden. Add payment or anything whose failure loses money or data. Everything else is a component test.
- **Where:** the web app sits in `web/` beside the API's `dev.ps1`, with the journeys in `web/e2e/`. Copy from `templates/web/`:
  - `playwright.config.example.ts` as `playwright.config.ts`;
  - `proxy.conf.example.mjs` as `proxy.conf.mjs` (Angular; Vite proxies in `vite.config.ts`);
  - `journeys.spec.example.ts` as `e2e/journeys.spec.ts`, rewritten for the project's journeys.
  Add `@playwright/test` as a dev dependency and the script `"e2e": "powershell -NoProfile -ExecutionPolicy Bypass -File ../dev.ps1 start && playwright test"`.
- **How it runs:** `npm run e2e` starts the API on a new throwaway database with the accounts `user` and `admin`, then Playwright starts the dev server. The dev server proxies `/api` to that API, so the browser sees one origin and the sign-in cookie works. `..\dev.ps1 stop` removes both afterwards.
- **Browser:** the config uses the installed Chrome (`channel: 'chrome'`), so a Playwright update downloads nothing. Without Chrome, delete that line and run `npx playwright install chromium`.
- A journey that cannot find a control by its role and label has found an accessibility bug: fix the label, not the selector.
