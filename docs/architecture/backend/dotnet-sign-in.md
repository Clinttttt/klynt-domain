# .NET sign-in

How the starter of [.NET API](dotnet-api.md) signs people in, and what to change for an admin, a deployment or another kind of client.

`Modules/Users` signs people in to a web app with username and password: `POST /api/users/register`, `/login`, `/refresh`, `/logout`, and `GET /api/users/me`, which the frontend calls on start.

- Signing in creates two tokens, both in HttpOnly cookies, which no script can read: a JWT access token for 15 minutes, and a random refresh token for 7 days, stored as a hash.
- When a request answers 401, the frontend calls `POST /api/users/refresh` once and repeats the request. Each refresh replaces both tokens and reads the user again.
- Logout ends the refresh token, and a role change applies at the next refresh: an access token already issued keeps working until it expires.
- `Jwt:SecretKey` signs the tokens: at least 64 random characters, one key for every server. The API does not start without it. `dev.ps1` and `deploy.ps1` create their own; otherwise use `dotnet user-secrets`, and a secret store when deployed.
- A signed-in request that changes data repeats the `XSRF-TOKEN` cookie in an `X-XSRF-TOKEN` header.
- Rate limits are policies in `Web/RateLimiting.cs`, put on an endpoint with `RequireRateLimiting`; a handler holds none. Sign-in and register allow 30 attempts a minute per address (`SignInAttemptsPerMinute`), then answer 429 with `Retry-After`.
- Passwords have at least 15 characters, NIST SP 800-63B-4's minimum without a second factor.
- First admin: register, run `UPDATE users.users SET role = 'Admin' WHERE username = 'ana';` on the database (usernames are stored in lower case), sign in again.
- Deployed: keep the Data Protection keys in shared storage, or a deployment makes the CSRF tokens of open pages wrong. Behind a proxy, set `ForwardedHeaders:TrustedProxies` to its address or network (`deploy.ps1` does), or all users share one sign-in limit. No wider range: a client inside it can fake its address.
- Mobile apps, other services and company accounts: an identity provider (OpenID Connect) proves who calls, and `users` holds the role. Find the user by issuer and user id, never by email; put its GUID and role in the claims.
- A project without sign-in copies the starter's `Modules/Users`, `Auth/`, `Web/RateLimiting.cs` and their lines in `Program.cs`.
