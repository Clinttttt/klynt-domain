# Angular

Angular 22 house rules. Shared rules (API contract, sign-in, security, frontend structure): [Web](web.md).

## Layout

A feature starts flat:

```text
features/orders/
├─ orders.routes.ts       ORDER_ROUTES, lazy-loaded from app.routes.ts
├─ order.model.ts         types matching the API contract
├─ order-api.ts           HttpClient calls with relative URLs, nothing else
├─ order-store.ts         signal state shared by the feature's pages, only when they share it
└─ order-list.ts / .html  routed page
```

Past about eight files: `data/` (model, API), `pages/` (routed, inject services) and `ui/` (presentational: inputs in, outputs out, no services). File `order-list.ts`, class `OrderList`; new files carry no `.component` suffix and folders no `index.ts` barrels.

## Components

- Standalone is the default: omit `standalone: true` and `CommonModule`.
- OnPush is the default change detection in v22 (the old default is now named `Eager`). The view updates from signals, inputs and template events; a plain field changed inside a `setTimeout`, promise or `subscribe` does not re-render, so set a signal there.
- `inject()` for dependencies. `input()`, `input.required()`, `output()`, `model()` and `viewChild()` instead of decorators, all `readonly`.
- Members only the template uses are `protected`.
- Host bindings and listeners go in the `host` object of `@Component`.
- Templates use `@if`, `@for` with `track item.id`, `@switch` and `@let`; `[class.active]` and `[style.width.px]` bindings instead of `ngClass` and `ngStyle`.
- Derived values are `computed()` signals read in the template, not method calls.
- Static images use `NgOptimizedImage` (`ngSrc`).

## State

- `signal()` for state, `computed()` for derived values, `linkedSignal()` for state that resets when its source changes.
- Replace objects and arrays (`items.update(list => [...list, item])`); mutating in place does not notify.
- `effect()` syncs with something outside Angular: `localStorage`, a chart library, the DOM. Copying one signal into another is a `computed()` or `linkedSignal()`.
- A feature store is `@Injectable()` listed in its route's `providers`, so it lives as long as the screen. App-wide state (current user, preferences) is a root service in `core/`: `@Injectable({ providedIn: 'root' })`, or `@Service()` where the project already uses it.
- RxJS for real streams: debounced search with `switchMap`, websockets, interceptors. Convert at the edge with `toSignal()`; a `subscribe` in a class ends with `takeUntilDestroyed()`.

## HTTP

- Reads that follow signals: `` httpResource(() => `/api/orders/${this.id()}`) ``, or `rxResource()` over the feature API's observable. Check `hasValue()` before `value()`; reading `value()` in the error state throws.
- Writes are methods on the feature API (`post`, `put`, `delete`); after success, `reload()` the resource or update the store.
- Interceptors are functions (`HttpInterceptorFn`, registered with `provideHttpClient(withInterceptors([...]))`). One prepends the API base URL; one handles transport failures (401 → refresh once, then sign in ([Web](web.md)), network or 5xx → notification). Expected failures (400, 409) are handled where the user acted.
- HttpClient uses `fetch` by default in v22; upload progress events need `withXhr()`.
- With cookie sign-in, HttpClient copies the `XSRF-TOKEN` cookie into an `X-XSRF-TOKEN` header on mutating requests to relative URLs. The API writes its antiforgery request token to that cookie and reads the header (`AddAntiforgery(o => o.HeaderName = "X-XSRF-TOKEN")`).

## Forms

- New forms use Signal Forms, stable in v22: `form()` from `@angular/forms/signals`, bound with `[formField]`. Existing Reactive Forms stay until a migration is asked for.
- Server field errors from ProblemDetails show on the matching fields.

## Routing

- Every feature route is lazy: `loadChildren: () => import('./features/orders/orders.routes').then(m => m.ORDER_ROUTES)`.
- `withComponentInputBinding()` so route parameters arrive as `input()`s.
- Guards and resolvers are functions (`CanActivateFn`). A guard is UX; the API still authorizes.

## Testing

- Vitest is the runner. API services: `provideHttpClient()` plus `provideHttpClientTesting()` and `HttpTestingController`.
- Components through `TestBed`; assert on the rendered DOM by role and text.
- Stores: call the method, assert the resulting signal values.
- Journeys in a real browser against the real API: [Browser tests](../../verification/web.md).
