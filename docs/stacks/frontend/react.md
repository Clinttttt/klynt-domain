# React and Next.js

React 19, with Next.js 16 (App Router) or Vite for a static or client-only site. Shared rules (API contract, sign-in, security, frontend structure): [Web](web.md).

## Layout (Next.js)

```text
src/
├─ app/                        routes only: page.tsx, layout.tsx, loading.tsx, error.tsx, api/v1/.../route.ts
├─ features/{feature}/         components, hooks, schemas for one feature
│  └─ server/                  queries and commands; first line `import "server-only"`
├─ components/                 shared presentational components
├─ server/                     db client, auth, shared server utilities
└─ lib/                        pure helpers usable on both sides
```

- `page.tsx` and `route.ts` stay thin, like an API endpoint: read params, check the session, call one function in `features/{feature}/server`, render or return its result.
- Database access lives only in `server/` folders. `server-only` turns an accidental client import into a build error.
- A feature never imports another feature's internals.

## Components

- Function components and hooks. A list `key` is a stable id, never the array index.
- Derive during render: a value computable from props or state is a `const` in the component, not state synced by `useEffect`.
- `useEffect` is for syncing with something outside React (subscriptions, browser APIs, a non-React widget). Data fetching goes through the data layer below, never `useEffect` plus `useState` per component.
- Where the React Compiler is enabled, write no `useMemo`, `useCallback` or `memo`; elsewhere add them only for a slow render you measured.
- State: local `useState` or `useReducer`; lift to the nearest shared parent; context for rarely changing values (theme, current user). A store library waits until many distant components write the same client state.

## Next.js 16

- Server Components by default. `'use client'` goes on the smallest leaf that needs state, effects or browser APIs; pass server-rendered content into it as `children`. Props crossing that boundary are plain serializable data.
- Fetch in the Server Component that needs the data. Start independent requests together (`Promise.all`) and wrap slow parts in `<Suspense>` so the page streams.
- Route handlers and Server Actions are public HTTP endpoints, callable without the UI. In each one: parse the input with a Zod schema, check the session and the permission for this record, then act. Expected failures return a typed result; the UI shows them.
- Caching is opt-in. With Cache Components (`cacheComponents: true`), mark cached functions with `"use cache"` plus `cacheTag()` and `cacheLife()`, and after a write call `updateTag(tag)` in a Server Action or `revalidateTag(tag, profile)` elsewhere. Per-user data stays out of shared caches.
- `proxy.ts` (renamed from `middleware.ts` in v16) does redirects, rewrites and headers. Authorization happens again in the page, handler or action, since a proxy check alone can be bypassed.
- Every route segment that loads data gets `loading.tsx` and `error.tsx`; `notFound()` for a missing record.
- Use `next/image`, `next/font` and `next/link` instead of raw `img`, font links and `a` for internal navigation.

## Vite (client-only)

- Server data goes through one data layer that caches and refetches (TanStack Query is the standard choice; adding it is an ask-first change).
- Routes are lazy-loaded with `React.lazy` and `<Suspense>`.
- Everything in the bundle is public; secrets and privileged calls belong to an API.

## Forms

- Validate with a Zod schema; the same schema runs again on the server.
- Next.js: `<form action={serverAction}>` with `useActionState` for result and errors, `useFormStatus` for the pending state.
- Server field errors show on the matching inputs.

## Testing

- Vitest with Testing Library for components and hooks; query by role and label.
- Journeys in a real browser against the real API: [Browser tests](../../verification/web.md).
- Server functions and route handlers: test the unauthorized and wrong-owner cases, not only the happy path.
- Database code runs against real PostgreSQL ([PostgreSQL](../databases/postgresql.md), Testing).
