// Test-only helpers of the browser tests: not built into dist (tsconfig.build.json).
import { QueryClient } from "@tanstack/react-query";
import { SessionProvider, Toaster, applyColorScheme, createApiClient, createFrameworkI18n, type Me } from "@trislabcompany/framework-ui";
import axe from "axe-core";
import type { ReactNode } from "react";
import { I18nextProvider } from "react-i18next";
import { MemoryRouter, Route, Routes } from "react-router";
import { render } from "vitest-browser-react";
import { IdentityProvider, type SsoProvider } from "../IdentityProvider";
import { IDENTITY_NAMESPACES, identityTranslations } from "../i18n";
import "./page.css";

/** A fake API answer: a status and a JSON body (or none). */
export interface FakeAnswer {
  status?: number;
  body?: unknown;
}

/** `"GET /identity/users/search"` (the path under /api/v1, without the query) to its answer. */
export type FakeRoutes = Record<string, FakeAnswer | ((request: { url: URL; body: unknown }) => FakeAnswer)>;

export interface FakeApi {
  fetch: typeof fetch;
  /** Every call so far, as `"POST /identity/invitations"`, with its JSON body. */
  calls: { route: string; url: URL; body: unknown }[];
}

/** A fetch that answers from `routes`, and 404 with a problem body for anything else. */
export function fakeApi(routes: FakeRoutes): FakeApi {
  const calls: FakeApi["calls"] = [];
  const fetchImpl = async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = new URL(String(input), location.origin);
    const method = (init?.method ?? "GET").toUpperCase();
    const route = `${method} ${url.pathname.replace(/^\/api\/v1/, "")}`;
    const body = typeof init?.body === "string" && init.body.length > 0 ? JSON.parse(init.body) : undefined;
    calls.push({ route, url, body });
    const handler = routes[route];
    const answer = typeof handler === "function" ? handler({ url, body }) : handler;
    if (!answer) {
      return new Response(JSON.stringify({ title: "Not Found", status: 404, detail: `No fake for ${route}` }), {
        status: 404,
        headers: { "Content-Type": "application/problem+json" },
      });
    }
    const status = answer.status ?? 200;
    const text = answer.body === undefined ? "" : JSON.stringify(answer.body);
    return new Response(status === 204 ? null : text, { status, headers: { "Content-Type": "application/json" } });
  };
  return { fetch: fetchImpl as typeof fetch, calls };
}

export const ME: Me = {
  id: "11111111-1111-1111-1111-111111111111",
  tenantId: "acme",
  email: "admin@acme.com",
  firstName: "Ada",
  lastName: "Admin",
  displayName: "Ada Admin",
  roles: ["Admin"],
};

export interface RenderPageOptions {
  /** The API's answers besides the session's. */
  routes?: FakeRoutes;
  /** The signed-in user (`ME` by default). */
  me?: Me;
  /** The permissions of the signed-in user; every one the page needs by default. */
  permissions?: string[];
  /** Signed out: the BFF answers 401 for /identity/me. */
  signedOut?: boolean;
  /** The address the page opens at, and the route pattern it is mounted on. */
  path?: string;
  pattern?: string;
  language?: "en-US" | "sl-SI";
  /** The SSO providers the product offers (the invitation page's button). */
  ssoProviders?: readonly SsoProvider[];
}

let run = 0;

/** Renders one page as a product would: i18n with the module's namespaces, the session, the module's provider, a router. */
export async function renderPage(ui: ReactNode, options: RenderPageOptions = {}) {
  const permissions = options.permissions ?? [];
  const api = fakeApi({
    "GET /identity/me": options.signedOut ? { status: 401, body: { title: "Unauthorized" } } : { body: options.me ?? ME },
    "GET /identity/permissions": options.signedOut ? { status: 401, body: { title: "Unauthorized" } } : { body: permissions },
    ...options.routes,
  });
  const bffFetch = (async () =>
    new Response(JSON.stringify({ isSignedIn: !options.signedOut, tenantSelection: null, twoFactorRequired: false }), {
      status: 200,
      headers: { "Content-Type": "application/json" },
    })) as typeof fetch;

  const storageKey = `module-identity.browser-test.${++run}`;
  const app = createFrameworkI18n<(typeof IDENTITY_NAMESPACES)[number]>({
    storageKey,
    eager: { common: {} },
    lazy: identityTranslations["en-US"],
    languages: { "sl-SI": identityTranslations["sl-SI"] },
  });
  await app.init("en-US");
  await app.loadNamespaces(IDENTITY_NAMESPACES);
  if (options.language && options.language !== "en-US") await app.changeLanguage(options.language);

  applyColorScheme("light");
  const client = createApiClient({ fetch: api.fetch });
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  const path = options.path ?? "/";
  const screen = await render(
    <I18nextProvider i18n={app.i18n}>
      <SessionProvider client={client} fetch={bffFetch}>
        <IdentityProvider client={client} queryClient={queryClient} ssoProviders={options.ssoProviders}>
          <MemoryRouter initialEntries={[path]}>
            <Routes>
              <Route path={options.pattern ?? path} element={ui} />
              <Route path="*" element={<p>Navigated away</p>} />
            </Routes>
          </MemoryRouter>
          <Toaster />
        </IdentityProvider>
      </SessionProvider>
    </I18nextProvider>,
  );
  return { screen, api, i18n: app.i18n };
}

/** The WCAG 2.2 A and AA violations axe finds in the element, as "rule: help (targets)" lines. */
export async function accessibilityViolations(element: Element = document.body): Promise<string[]> {
  const result = await axe.run(element, { runOnly: { type: "tag", values: ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"] } });
  return result.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.map((n) => n.target.join(" ")).join(", ")})`);
}
