---
paths:
  - "src/BuildingBlocks/Web/**"
  - "src/BuildingBlocks/Quota/**"
  - "src/Tests/TestHost/**"
  - "src/Modules/**"
---

# Web security & request governance

CORS, security headers, rate limiting, idempotency, quota enforcement. `src/BuildingBlocks/Web/` + `Quota/`.
For auth/JWT/permissions see `modules/identity.md`; for the global exception handler see `api-conventions.md`.

## The security model (D-46)

What every module and product keeps. Parts marked "step 38b" are decided and not built yet; until then the code works as `modules/identity.md` describes.

- **Authentication says who you are; authorization what you may do.** Users sign in with e-mail and password, or with single sign-on (OpenID Connect through the BFF; the starters use Trislab's Entra ID). Accounts are global, with a membership per tenant; the only way into a tenant is an invitation.
- **Permissions are code.** A module declares them in `.Contracts/Authorization/<Name>Permissions.cs` (`Permissions.{Resource}.{Action}`, flagged basic or root) and registers them; every endpoint has `.RequirePermission(...)` or `.AllowAnonymous()` with the reason, and a test. A tenant combines permissions into its own roles and groups; it never defines a permission.
- **The server decides.** Permissions are read from the database and cached per user and tenant (`modules/identity.md`), never from token claims. The front ends only hide what the user can't do.
- **The token stays small.** It carries only `jti`, `sub`, `tenant`, `sst` (the stamp hash), `sess` and, while impersonating, `act_sub` and `act_tenant` (`IdentityService.CreateBasicClaims`). No e-mail, name, phone, image, language or role. `SlimTokenTests` pins the claim list and a 1024-character limit. Never add a claim: add a field to `GET /identity/me`.
- **Who the user is comes from the server.** `GET /identity/me` (name, e-mail, image, language, roles, the actor while impersonating) and `GET /identity/permissions`, both cached per user and tenant under the user's tag (`UserInfoService`, `UserPermissionService`). `InvalidatePermissionCacheAsync` clears both and sends the realtime event `UserInfoChanged` to the user's open pages; call it after every change to a user's roles, groups, memberships or profile. On the server, read a name with `IIdentityService.GetDisplayNameAsync` and the language with `IUserLocaleSource`; `ICurrentUser` has only ids and claims.
- **No token in the browser:** each front end talks to its backend-for-frontend, a host with the building block `Trislab.Framework.Bff` (`services.AddTrislabBff(configuration)`, `app.MapTrislabBff()`). The browser holds only the session cookie (`__Host-bff`: httpOnly, Secure, SameSite=Strict, path `/`).
  - **Sign-in, tenant choice and switch, impersonation** (`BffOptions.TokenRoutes`) go through the BFF like any `/api` call; it keeps the answer's tokens in a new session (a new id each time) and gives the browser the answer without them.
  - **The session** is in the distributed cache, encrypted with Data Protection, and lives as long as its refresh token. Several BFF replicas need Redis and a shared Data Protection key ring.
  - **Every `/api` call** (also SignalR and SSE) is forwarded with the session's bearer and `X-Trislab-App` from `Bff:App`; the browser's cookie and its own app header never reach the API.
  - **The API requires the app** in multi-tenant mode: a sign-in or tenant choice without `X-Trislab-App: admin|dashboard` gets a 400, and a switch or refresh keeps its session's app, so every session belongs to one app and the product admin only ever signs in to the admin console. A direct client (Scalar, a script, a test) names the app itself; a service-account key needs none (`AppBoundaryTests`).
  - **Refresh:** the BFF refreshes a minute before the access token expires, one refresh per session at a time (the API takes a reused refresh token for theft). A refused refresh ends the session; an unreachable API keeps it. The refresh route is closed to a browser session (404).
  - **Sign-out** is `POST /bff/logout`: the BFF revokes the session in the API (`DELETE /identity/sessions/{sess}`), drops it and deletes the cookie. `GET /bff/session` answers `isSignedIn`.
  - **Antiforgery:** every unsafe request of a browser session (sign-in and sign-out too) carries the `X-CSRF` header (any value), or the BFF answers 403. A cross-site page can't set it without a CORS preflight, which the BFF never answers.
  - **Single sign-on** runs the OpenID Connect code flow with PKCE between the BFF and the provider (`Bff:Sso:{name}`: `Authority` of one Entra ID tenant or another issuer, `ClientId`, `ClientSecret` from Key Vault, `Scopes`, by default `openid email`). `GET /bff/sso/{name}/login?returnUrl=&tenant=` starts it (a tenant that is not a tenant id is a 400); the provider answers by form post only to `/bff/sso/{name}/callback` (registered with the provider; a GET is refused). The BFF host needs forwarded headers to build that address, and every replica a shared, persisted Data Protection key ring for the flow's state.
    - The BFF sends the ID token to the API's `POST /identity/token/sso` with its app and the browser's address, keeps the tokens in a new session and redirects to `returnUrl` (a local path only, else `/`). **Only the BFF calls that route:** forwarded from a browser or a caller with its own bearer it is a 404, so an ID token never becomes a session without the flow's state, nonce and PKCE.
    - **An account with an authenticator app gives its code after SSO too:** the provider never replaces the account's own second factor. `GET /bff/session` answers `twoFactorRequired`, and the front end posts the code to `POST /bff/sso/two-factor` (with `X-CSRF`). The waiting sign-in, with the ID token, stays 5 minutes in the distributed cache, encrypted; the browser holds only a random id (`__Host-bff-2fa`).
    - A user with several tenants gets the choice in `GET /bff/session` (`tenantSelection`, from a 5-minute encrypted cookie) and posts it to `/token/select` as after a password sign-in. A refusal redirects to `Bff:SsoErrorPath` with `?ssoError=` and the API's code; a failed flow is logged with the provider's error code only (its description may name the user). `BffSsoTests` pin it.
  - **The API trusts only `SsoOptions:Providers:{name}`** (`Authority`, `ClientId`, the subject, e-mail and verified-e-mail claims; none by default). The ID token must be signed by the provider's published keys with an asymmetric algorithm, meant for our client id, unexpired, at most `MaxTokenAge` (10 minutes) old and unused (`UsedSsoTokens` keeps the hash of its signed part until it expires). A provider whose keys can't be read is a 503 (`Identity.SsoUnavailable`).
    - The account is the one linked to the provider's subject (`UserLogins`); at the first sign-in, the account with the token's address when the provider verified it (`email_verified`, Entra ID's `xms_edov`) and the owner confirmed it with us. SSO never creates an account and never signs in a service account.
    - **The second factor:** an account with an authenticator app gives its code (`Identity.TwoFactorRequired`, then the same ID token with `twoFactorCode`). A wrong code counts as a failed attempt for SSO and password sign-in alike (`TwoFactorVerifier`), and a right first factor alone never resets the count, so guessing codes locks the account out.
    - Only after the code is the token used up and a first sign-in linked, audited as `SignInLinked` in every tenant of the account. Then the account, membership, tenant and app are checked like a password sign-in. `SsoSignInTests` pin it.
  - **A tenant can require single sign-on** (`PUT /identity/sign-in-policy`, permission `SignInPolicy.Manage`; one row per tenant in the global `TenantSignInPolicies`):
    - Every session records how it signed in (`UserSessions.SignInMethod`: `password` or `sso:{provider}`), and so does a selection token; a switch keeps its session's.
    - Every step that opens a tenant checks the policy: the sign-in (a tenant that requires another method is left out of the list, and refused when it is the only one or the one asked for), the tenant choice, a switch and every refresh. A refusal is 403 `Identity.SsoRequired` with the provider in `errors[0]`; a refresh that fails it also revokes the session.
    - Only a session signed in by the provider can require it (409 `Identity.SsoPolicyNeedsSsoSession`), so an administrator never locks the tenant against themselves. Requiring it revokes the tenant's other sessions (they end at their next refresh) and is audited as `SignInPolicyChanged`.
    - **Invitations:** a new member of such a tenant can't accept with a password (403 `Identity.SsoRequired`). The BFF's accept page submits a form to `POST /bff/sso/{name}/login` with `invitation` (never a URL; the flow's encrypted state carries it), and `/token/sso` accepts the invitation when the provider's sign-in is the invited account's: its linked subject, or the address the provider verified. A new account is then confirmed with no password. Any tenant takes an invitation accepted this way. `SsoTenantPolicyTests` and `BffSsoTests` pin it.
  - **A caller with its own `Authorization` header** (a script, a service account) passes through unchanged: no session is added and none is made.
  - **In the browser,** `@trislabcompany/framework-ui` is the only way to the API: `createApiClient` (own origin only, `X-CSRF` on unsafe calls, no token), the BFF's routes (`getBffSession`, `signOut`, `ssoLoginUrl`, `acceptInvitationBySso`) and `SessionProvider` with `Can` for hiding what the permissions don't allow. A module package or a product page never calls `fetch` on the API itself.
  - The BFF's calls to the API use their own handler (`BffApiChannel`), never `IHttpClientFactory`: a host's resilience handler would retry a refresh and cut streams. `BffTests` pin all of the above.
- **Machines use service accounts** (`Features/v1/ServiceAccounts`): a tenant admin (`Permissions.ServiceAccounts.Manage`; giving roles also needs `Permissions.Users.ManageRoles`) creates one with roles and gets an API key, `tlk_<prefix>_<secret>`, shown once, stored as a SHA-256 hash, expiring in 1 to 365 days, revocable. `POST /identity/token/key` (anonymous, the `auth` rate limit, one 401 for every refusal) exchanges it for a 15-minute access token, the same small token as a person's, with no refresh token. Creating, deleting, key creation, revocation and every refused exchange are audited. A service account is never a person: no password, an address in `.invalid`, left out of the people lists and the invitations.
- **The product admin** is a member of the root tenant (called "operator" in older code and texts). In another tenant the product admin only reads (D-44, `modules/multitenancy.md`); they may also lock or unlock an account (`POST /identity/accounts/{id}/lock`, `/unlock`, `Users.Lock`) and invite a user in a tenant's name (`POST /identity/tenants/{id}/invitations`, `Users.InviteToTenant`), through root endpoints with a reason, audited (`modules/identity.md`).
- **Signing keys** (`JwtSigningKeys`): `JwtOptions:Algorithm` is `HS256` (the default, one secret in `JwtOptions:SigningKey`) or `RS256` (an RSA private key in PEM, at least 2048 bits, with `JwtOptions:KeyId` written as `kid`). Switch to RS256 when another service validates tokens. Rotate by moving the old key to `JwtOptions:PreviousKeys` (`KeyId`, `Key`) until its last token has expired. Only the configured algorithm is accepted. The audit subject hash (`AuditSubjectHasher`) is keyed from the signing key, so a rotation changes the hash of later failed sign-ins.
- **OpenAPI and Scalar** are on only in Development by default (`OpenApiOptions.IsEnabled`: `OpenApiOptions:Enabled` when set, otherwise the environment), and public there for the developer's browser. Anywhere else a host turns them on, `UseTrislabOpenApi` requires `Permissions.OpenApi.View` (Admins and the product admin); `OpenApiAccessTests` pins both. Nothing lets a path through without authorization any more.
- **Every change to security data is audited** (sign-in events, memberships, roles, permissions, groups, service accounts) through `IdentityAuditor`, with the role, group or account as the subject and the actor in the data: `RoleCreated`, `RoleUpdated`, `RoleDeleted`, `RolePermissionsChanged` (granted and revoked), `GroupCreated`, `GroupUpdated` (roles added and removed), `GroupDeleted`, `GroupMembersAdded`, `GroupMemberRemoved` (`RoleAndGroupAuditTests`). A new kind of security change adds its `SecurityAction` at the end of the enum.

## CORS (`Web/Cors/`) — the SignalR gotcha

Policy `TrislabCorsPolicy`. When `CorsOptions.AllowAll=true` it uses **`SetIsOriginAllowed(_ => true).AllowAnyHeader().AllowAnyMethod().AllowCredentials()`** — deliberately **NOT `AllowAnyOrigin()`**. `Access-Control-Allow-Origin: *` is illegal with credentialed requests, and **SignalR's negotiate always runs credentialed**, so `AllowAnyOrigin()` silently breaks SignalR while REST keeps working. Never "simplify" it to `AllowAnyOrigin()`. `UseTrislabCors()` runs **before** `UseHttpsRedirection()` so OPTIONS preflight isn't 307-redirected.

## Front-end origin for outbound links (`Web/Frontend/`)

`IFrontendOriginResolver` builds the origin of user-facing links sent in e-mails (password reset, e-mail confirmation). Backed by **`FrontendOptions`**, deliberately separate from `CorsOptions`: CORS governs which browsers may *call* the API, this governs which origins may appear *inside an outbound link*. Never merge the two lists — coupling them breaks same-origin/reverse-proxy topologies and overloads a security boundary.

- **`ResolveForCurrentRequest()`** — self-service flows only (forgot-password, self-register), where the caller *is* the recipient. Validates the request `Origin` against `FrontendOptions:AllowedOrigins` and returns the **canonical configured entry**, never the client's string. Present-but-unlisted against a non-empty list → `CustomException(HttpStatusCode.BadRequest)`: these endpoints are anonymous, so a forged header must never reach an e-mail. No `Origin` header, or an empty/all-unparseable list, falls through to the default.
- **`ResolveDefault()`** — product-admin-driven flows (admin register, resend-confirmation) and background jobs, where the caller is **not** the recipient. Chain: `FrontendOptions:DefaultOrigin` → throw. Never the caller's `Origin`, or a product admin would send a tenant user a link into the admin console; and never the request's `Host` either, which is the same string under a different name. There is deliberately no fallback to `OriginOptions:OriginUrl`: these links address SPA routes (`/confirm-email`, `/reset-password`), so the API's own origin would 404 them.

Picking the wrong method is a silent bug — both compile and both return a plausible origin. Match the method to **who receives the link**, not to who sent the request.

No `ValidateOnStart` on `FrontendOptions`, on purpose: a deployment that never sends such a link must not be taken down by the setting. `UseTrislabPlatform` logs at startup instead — `Warning` for an empty or all-typo allow-list (counted after normalization, so a list of nothing but typos reports as the empty list it effectively is), `Error` for a missing `DefaultOrigin`, since without it those flows return 500 rather than degrading. `OriginOptions:OriginUrl` keeps its own job — the API's own public base for back-end-served assets (avatars), read through `IRequestContext.Origin`.

## Security headers (`Web/Security/`)

`UseTrislabSecurityHeaders()` sets `X-Content-Type-Options`, `X-Frame-Options: DENY`, `Referrer-Policy`, HSTS (HTTPS), and a CSP. `SecurityHeadersOptions.ExcludedPaths` defaults to `["/scalar","/openapi"]` (they manage their own scripts) — keep those excluded.

## Health endpoints (`Web/Health/`)

The probes `GET /api/health/live` and `/ready` are anonymous, so they answer the overall status only, never which check failed or its data. `GET /api/health/details` runs every check with its details and needs `Health.View` (Admin, and the product admin). A check whose outage must not take the instance out of service is registered `Degraded` with the tag `HealthCheckTags.DetailsOnly` (`Shared/Health`): only `/details` runs it. File storage is one: `AddTrislabStorage` registers `storage`, which lists one key of the S3 bucket (the credentials need `s3:ListBucket` on the prefix) or writes and deletes a file in the local folder. The storage service itself turns every error into "not found", so never build a health check on it. A host that maps its own probes (`/readyz`) leaves the details-only checks out with a predicate, as `src/Tests/TestHost/Program.cs` does.

## Rate limiting (`Web/RateLimiting/`)

Chained partitioned fixed-window limiter: **tenant → user → IP** (defaults 1000 / 200 / 300 per 60s) + a stricter named `"auth"` policy (10/60s). Health paths are unlimited. Rejection → 429 + ProblemDetails + `Retry-After`. `RateLimitingOptions.Enabled` is read **eagerly** — when false the middleware is skipped entirely (tests set it via env var before host build).

## Idempotency (`Web/Idempotency/`)

Opt-in per endpoint with **`.WithIdempotency()`** on **authenticated** POST/PUTs that must be replay-safe (e.g. CreateTenant). Reads `Idempotency-Key` (max 128 chars, `DefaultTtl` 24h); a replay returns the cached status + body + `Location`/`ETag` and `Idempotency-Replayed: true`.

- **Key scope:** resolved tenant (never the raw `tenant` header) + operation (method + route pattern) + route values + caller (`GetUserId()`, else `"anon"`), via `CacheKeys.IdempotencyEntry`.
- **Only 2xx is stored**, before the body is sent, on `CancellationToken.None`. Probe and write must share one `IDistributedCache` + key + serializer, or replay silently never engages.
- **Concurrent duplicates:** in-flight reservation under a `lock:` prefix (Redis `SET NX`, else in-process, `ReservationTtl` default 1m); cache re-probed after the lock; duplicate in flight → **409** + `Retry-After: 1`. Probe, reserve and release all fail open.
- **`RequestAborted` is detached** while the handler runs, so a client disconnect can't cancel a committed side effect. Keep these handlers short; **never** on streaming or large-file endpoints (the response is buffered).
- **Never on `AllowAnonymous()`** endpoints — all anonymous callers share `"anon"`. `IdempotencyWiringTests` fails the build if one appears.

## Bot protection (`Web/BotProtection/`)

- A public form (an anonymous endpoint that creates something: a contact form, a sign-up, a lead) ends with `.RequireTurnstile()`. The filter refuses a request without a valid token in `X-Turnstile-Token` before the handler runs: 400 without a token, 403 when Cloudflare refuses it, 503 when the check can't be made.
- It **fails closed**: with no `TurnstileOptions:SecretKey` every request is refused. Never add a switch that lets requests through; locally and in tests use Cloudflare's test secrets (`TurnstileOptions.TestSecretThatPasses` / `TestSecretThatFails`).
- The front end renders `Turnstile` from `@trislabcompany/framework-ui` with the `PUBLIC_TURNSTILE_SITE_KEY` setting. Details: `docs/bot-protection.md`.

## Quota enforcement (`Quota/`)

`QuotaEnforcementMiddleware` charges 1 `ApiCalls` unit per request via `CheckAndRecordAsync`; over-limit → 429 + ProblemDetails + `Retry-After`, and sets `HttpContext.Items[QuotaRejected]` so auditing can tag it. Resources: `ApiCalls` (counter), `StorageBytes`, `Users`, `ActiveFeatureFlags` (gauges). Skips health/metrics, unresolved tenants, and the root tenant. **Pipeline:** runs after auth (needs tenant) and after the rate limiter. Inject `TimeProvider` (not `DateTimeOffset.UtcNow`) for any time math here — the subsystem is `TimeProvider`-based.

`IQuotaService`: `CheckAsync` (no mutation), `RecordAsync` (increment), `CheckAndRecordAsync` (atomic — won't increment past the limit). Store: Redis (`RedisQuotaService`) or per-process `InMemoryQuotaService` (dev/test). `NoopQuotaService` when disabled.

## Identity: accounts, invitations and sessions (`Modules/Identity`)

The rules every change to sign-in, users or sessions keeps (details in `modules/identity.md`):

- **Nobody but the owner sets a password or confirms an e-mail.** Users join a tenant by invitation; the owner accepts the single-use, hashed, expiring, revocable link. No endpoint lets an administrator set another user's password or confirm another user's e-mail.
- **No account enumeration.** Sign-in, self-registration, forgot-password and reset answer the same, and take the same least time, whether or not an address has an account; a lockout is shown only to a caller with the right password.
- **Re-check after the password.** Every token the server issues after sign-in (selection, refresh, switch) re-checks the account, the stamp, the membership, the tenant and the app boundary.
- **Tokens:** selection tokens work once; refresh tokens rotate atomically and their reuse ends the session; an access token names its session (`sess`), and a tenant switch needs that session live; a password change or reset ends every session of the account, in one transaction with the new password.
- **Confirming an e-mail needs the code and the password** (`POST /confirm-email`): the code proves the mailbox, the password proves who signed up, so registering someone else's address never yields an account its owner confirms by opening the link.
- **Invitations:** the answer and its least duration are the same for a new and an existing address; an account created for an invitation that is revoked unclaimed is deleted with it.
- **E-mailed links never sit in clear in the job store:** every e-mail is queued through `IBackgroundMailer`, which encrypts it with Data Protection (jobs.md). Audit records name a failed sign-in by a keyed hash of the address (`AuditSubjectHasher`, an HMAC with a key derived from the JWT signing key), never the address.
- **Audit every security event** with `IdentityAuditor` (`SecurityAction`), in the tenant the event is about. Never put a password, a token or an e-mail body in an audit record or a log.
- **Rate-limit** every anonymous Identity endpoint, and sending an invitation (it sends an e-mail), with the `auth` policy. `AuthRateLimitWiringTests` finds every anonymous Identity endpoint by its metadata, so a new one can't be missed; listing and revoking invitations are Admin calls under the global limiter.
