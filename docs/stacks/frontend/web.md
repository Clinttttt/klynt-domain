# Web

House rules for anything a browser calls: sign-in from a browser, CORS, security and quality. The HTTP contract: [API contracts](../../concerns/api-contracts.md). Frontend structure: [Web frontend structure](../../architecture/web/frontend.md). Framework specifics: [Angular](angular.md), [React and Next.js](react.md). Server-side .NET rules: [.NET](../backend/dotnet.md).

## Sign-in from a browser

- Tokens live in HttpOnly, Secure, `SameSite=Lax` cookies that the API sets, never in `localStorage` or `sessionStorage`, which any injected script can read. With an identity provider, the backend keeps its tokens (backend-for-frontend).
- On a 401, call `POST /api/users/refresh` once, then repeat the request; requests that fail together share one refresh. Refresh answers 401: go to sign-in. It answers 409: another tab has just refreshed, so repeat the request.
- Cookie sign-in needs CSRF protection on every state-changing request: ASP.NET Core antiforgery with the token sent in a header. The .NET starter does both ([.NET API](../../architecture/backend/dotnet-api.md#sign-in)).
- Mobile apps are not browsers: tokens there go in the platform's secure storage.
- Same origin first: serve the SPA from the API's origin, and in development proxy `/api` through the dev server. Then CORS is not needed.
- When CORS is needed, list the exact origins from configuration. `SetIsOriginAllowed(_ => true)` with credentials lets any site call the API as the user.

## Security

Mapped to OWASP Top 10:2025.

- Broken access control (A01): every request is authorized on the server; a hidden button or route guard is UX only. A server that fetches a URL supplied by the user checks it against an allow-list (SSRF).
- Misconfiguration (A02): HTTPS with HSTS in production; a Content-Security-Policy starting from `default-src 'self'`; `X-Content-Type-Options: nosniff`; `frame-ancestors 'none'`. Developer exception pages, Swagger UI and permissive CORS stay in Development.
- Supply chain (A03): commit the lockfile, install with `npm ci` in CI, run `npm audit` and `dotnet list package --vulnerable`. A new package: Ask first in the [Klynt skill](../../../skill/engineering-judgment/SKILL.md), section 5.
- Injection (A05): frameworks escape text by default. The holes are raw HTML (`[innerHTML]`, `bypassSecurityTrust*`, `dangerouslySetInnerHTML`) and URLs from users (`javascript:` links). User HTML goes through a sanitizer first.
- Authentication failures (A07): rate-limit sign-in, sign-up and password reset; the same response for an unknown account and a wrong password.
- Exceptional conditions (A10): fail closed. An error inside an authorization, payment or validation check denies the request.
- Uploads: limit the size, check the type from the content, store outside the web root under a generated name.
- Everything shipped to the browser is public: `environment.ts`, `VITE_*` and `NEXT_PUBLIC_*` values hold no secrets.

## Quality

- Accessibility, WCAG 2.2 AA: `button` for actions, `a` for navigation, a label for every input, keyboard reach with visible focus, 4.5:1 text contrast, `alt` on images. Check key pages with axe.
- Performance, Core Web Vitals at p75: LCP ≤ 2.5 s, INP ≤ 200 ms, CLS ≤ 0.1. Lazy-load feature routes; give images width and height.
- Tests: Vitest for logic and components; Playwright for the few journeys that must never break ([Browser tests](../../verification/web.md)). Select elements by role and label (`getByRole`), not CSS classes.
