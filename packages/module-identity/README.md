# @trislabcompany/module-identity

The pages of the framework's Identity module, for every product that runs it: the saas dashboard, a webapp's staff area, the product admin console's own tenant. A tenant admin manages the people of their tenant here, and every user their own account's security.

| Page (`IDENTITY_ROUTES`) | Path | Needs | What it does |
| --- | --- | --- | --- |
| `users` | `users` | `Permissions.Users.View` | The members: search, filter by status and role, invite by e-mail, the open invitations |
| `user` | `users/:userId` | `Permissions.Users.View` | One member: roles, activate or deactivate, sessions, a product admin's request to look in (D-44) and, once the user approved it, its start |
| `roles`, `role` | `roles`, `roles/:roleId` | `Permissions.Roles.Update` | The tenant's roles and the permissions of each, grouped as the server's catalog lists them |
| `groups`, `group` | `groups`, `groups/:groupId` | `Permissions.Groups.Update` | Groups with their roles and members |
| `sessions` | `sessions` | `Permissions.Sessions.ViewAll` | Every signed-in session of the tenant; end one or all of a user's |
| `audits` | `audits` | `Permissions.AuditTrails.View` | The audit log: who changed what, security events, errors |
| `signInPolicy` | `sign-in-policy` | `Permissions.SignInPolicy.View` (`.Manage` to change) | Whether the tenant's members must sign in through one SSO provider |
| `security` | `security` | signed in | The user's password, two-factor sign-in, linked single sign-on providers (link one, remove one) and own sessions |
| `acceptInvitation` | `accept-invitation` | nothing (public) | The invitation link: set a password, or sign in with the organization's SSO, and join |

The pages are built from framework-ui's UI kit, call the API through the product's BFF (backend for frontend) with framework-ui's `createApiClient`, never handle a token, and hide what the user's permissions don't allow (`/identity/permissions`); the API checks every call again. The rules are tl-framework `.claude/rules/architecture.md`, "The client side of a module".

## Install

```bash
npm install @trislabcompany/framework-ui@<version> @trislabcompany/module-identity@<version> --save-exact
```

Both at the same framework release: this package's peer range is its own release's framework-ui. Its other peers are the app's React 19, React Router 7 or 8, i18next and react-i18next. It brings TanStack Query (with its own cache unless the product passes one) and `qrcode`.

## Set it up

1. **The styles:** next to framework-ui's, so Tailwind builds the pages' classes.

   ```css
   @import "tailwindcss";
   @import "@trislabcompany/framework-ui/theme.css";
   @import "@trislabcompany/framework-ui/tailwind.css";
   @import "@trislabcompany/module-identity/tailwind.css";
   ```

2. **The texts:** the module's namespaces (all start with `identity`) go into the product's `createFrameworkI18n`, and the product loads them with the pages. They are cached like the product's own: one hashed file per namespace and language, and the product's overrides apply over them.

   ```ts
   import { IDENTITY_NAMESPACES, identityTranslations } from "@trislabcompany/module-identity";

   const framework = createFrameworkI18n({
     storageKey: "my-product.web",
     eager: { common },
     lazy: { ...productLazy, ...identityTranslations["en-US"] },
     languages: { "sl-SI": { ...namespacesFromGlob(import.meta.glob("./locales/sl-SI/*.json")), ...identityTranslations["sl-SI"] } },
   });
   ```

3. **The providers:** `IdentityProvider` inside framework-ui's `SessionProvider`, with the same API client, and one `Toaster`.

   ```tsx
   const client = createApiClient({ onUnauthorized: () => location.assign("/login") });

   <SessionProvider client={client}>
     <IdentityProvider client={client} basePath="/identity" ssoProviders={[{ name: "entra", label: "Microsoft" }]}>
       <RouterProvider router={router} />
     </IdentityProvider>
     <Toaster />
   </SessionProvider>
   ```

   - `basePath`: where the product mounts the pages; the links between them start there.
   - `ssoProviders`: the providers the product's BFF offers (its `Bff:Sso` settings), for the invitation page's "Sign in with ..." buttons and the security page's "Link ..." buttons. None by default.
   - `signInPath`: the product's sign-in page, which its BFF serves; the invitation page links to it. Default `/login`.
   - `impersonationTarget`: the app an impersonation started on the user page goes to, as the BFF names it in `Bff:Impersonation:Targets` (the admin console says `dashboard`). The BFF hands it over with a one-time code, and the browser lands there as the user, read only. Without it, the impersonation stays in this app and the page reloads (a tenant Admin looking in as a member of their own tenant).
   - `queryClient`: the product's own TanStack Query cache, when it has one.

4. **The routes:** `IDENTITY_ROUTES` are values; the product mounts the ones it offers, in its own router and layout, behind its own gate. The invitation link (`public: true`) goes outside the signed-in layout.

   ```tsx
   // React Router's data router (the saas dashboard)
   const identity = IDENTITY_ROUTES.filter((r) => !r.public).map((r) => ({
     path: `identity/${r.path}`,
     lazy: async () => {
       const [page] = await Promise.all([r.load(), loadNamespaces(r.namespaces)]);
       return { Component: guarded(r.permission, page.default) };
     },
   }));
   ```

   ```tsx
   // <Routes> with React.lazy (the webapp)
   const pages = Object.fromEntries(
     IDENTITY_ROUTES.map((r) => [r.id, lazy(() => Promise.all([r.load(), loadNamespaces(r.namespaces)]).then(([page]) => page))]),
   );
   ```

**Impersonation (D-44, D-46).** The user page asks a user for read-only access (a reason, recorded in the audit log); the user approves or denies it on their own page; the approved request shows "Approved: start looking in", which starts it once. No token reaches the page: the product's BFF keeps it (`.claude/rules/security.md` in tl-framework). Put `<ImpersonationBanner />` at the top of every layout, inside `IdentityProvider`: while someone looks in it says who looks in as whom and ends it (`identityApi.endImpersonation`), after which the page reloads. The BFF side is the product's `Bff:Impersonation` settings: the admin console lists `Targets:dashboard:RedeemUrl` (the dashboard's `/bff/impersonation/redeem`), and the dashboard lists the admin console's origin in `AllowedOrigins`.

The API's calls are also exported (`identityApi`, `sessionsApi`, `auditsApi`, `signInPolicyApi`, `ssoLinksApi`) with the DTO types, for a product's own pages that need a user list or the roles.

## Working on it

framework-ui comes from `../framework-ui` through a `file:` link, so build it first (`npm ci && npm run build` there); `scripts/affected-tests.ps1` does that. Then:

```bash
npm ci
npx playwright install chromium   # once
npm test   # type check, the tests, the build, the colour and translation checks
```

| Project | Files | What it checks |
| --- | --- | --- |
| `unit` | `*.test.ts` | In Node: the API client's calls, the route list, the translations in both languages, and the package's boundary (`src/boundary.test.ts`: framework-ui's index and the peers only, no token anywhere) |
| `browser` | `*.browser.test.tsx` | Each page in Chromium with Tailwind, a signed-in session and a fake API (`src/testing/render.tsx`): its data, its main action's call, what a missing permission hides, and the WCAG 2.2 AA rules of axe |

A DTO change in `Modules.Identity.Contracts` or `Modules.Auditing.Contracts` changes `src/api/types.ts` in the same pull request.
