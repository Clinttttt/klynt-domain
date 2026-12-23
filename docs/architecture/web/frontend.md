# Web frontend structure

Where frontend code goes, in any framework. Framework specifics: [Angular](../../stacks/frontend/angular.md), [React and Next.js](../../stacks/frontend/react.md). The contract with the API: [API contracts](../../concerns/api-contracts.md).

- A new app beside an API gets its browser tests with its first screen: [Browser tests](../../verification/web.md).
- Folders by feature, mirroring the API's modules: `core/` (interceptors, guards, auth, layout shell), `shared/` (presentational components, pipes, pure utilities, no HTTP), `features/{feature}/`. A feature never imports another feature; code two features need moves to `shared/` or `core/`.
- One API client per feature returns typed data; components never build URLs. The API base URL lives in one place.
- Server state (data from the API, which can go stale) lives in the data layer: `httpResource`, TanStack Query, Server Components. Client state (open dialog, draft, selected tab) lives in the component, or in a feature store when siblings share it. A global store waits until many features write the same state.
- Every async view has loading, empty, error and success states.
- The client validates for fast feedback; the server validates everything again. Map ProblemDetails `errors` onto the matching form fields.
