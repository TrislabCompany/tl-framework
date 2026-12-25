// The calls every app's shell makes to the framework's endpoints: the session and sign-in, who is signed in and what
// they may do, the profile, the sessions, the notifications, and what the dashboard's overview reads. The product says
// who the person is; its own endpoints are its own routes.
import { json, noContent, paged, problem, type Route } from "./http.js";

/** A text in the languages the product has, keyed by language ("en", "sl-SI", ...). English is the fallback. */
export type LocalizedText = Record<string, string>;

/** The text in the language on screen: the exact tag, then the language alone, then English, then any. */
export function localized(text: LocalizedText, language: string = document.documentElement.lang): string {
  const wanted = language.toLowerCase();
  const find = (match: (key: string) => boolean) => Object.entries(text).find(([key]) => match(key.toLowerCase()))?.[1];
  const base = wanted.split("-")[0] ?? "";
  return (
    find((k) => k === wanted) ??
    find((k) => k === base) ??
    find((k) => base !== "" && k.split("-")[0] === base) ??
    find((k) => k.split("-")[0] === "en") ??
    Object.values(text)[0] ??
    ""
  );
}

export interface MockUser {
  id: string;
  email: string;
  firstName: string;
  lastName: string;
  tenantId: string;
  tenantName: string;
  phoneNumber?: string;
  locale?: string | null;
  roles?: string[];
  permissions?: string[];
}

export interface MockNotification {
  id: string;
  type: string;
  title: LocalizedText;
  body: LocalizedText;
  link?: string | null;
  source?: string;
  readAtUtc?: string | null;
  createdAtUtc?: string;
}

export interface ShellOptions {
  /** The person signed in when the prototype opens. */
  user: MockUser;
  /** Checks a sign-in: the person, or the reason it is refused. Without it any e-mail and password sign in. */
  signIn?: (email: string, password: string) => MockUser | string;
  notifications?: MockNotification[];
  /** The tenant's theme as the API returns it; without it the theme endpoints are not mocked. */
  theme?: unknown;
  /** Where "signed out" is kept; default the tab's sessionStorage. */
  storage?: Pick<Storage, "getItem" | "setItem">;
}

const SIGNED_IN_KEY = "tl.prototype.signed-in";

export function shellRoutes(options: ShellOptions): Route[] {
  const storage = options.storage ?? sessionStorage;
  let user = options.user;
  let signedIn = storage.getItem(SIGNED_IN_KEY) !== "false";
  let twoFactorEnabled = false;
  let imageUrl: string | null = null;
  let profileVersion = 1;
  let theme = options.theme;
  let preferences: Record<string, unknown> = {};
  const now = () => new Date().toISOString();
  let notifications = (options.notifications ?? []).map((n) => ({ readAtUtc: null, createdAtUtc: now(), ...n }) as Required<MockNotification>);
  const revoked = new Set<string>();
  const signInto = (value: boolean) => {
    signedIn = value;
    storage.setItem(SIGNED_IN_KEY, String(value));
  };
  const profile = () => ({
    id: user.id,
    userName: user.email,
    email: user.email,
    firstName: user.firstName,
    lastName: user.lastName,
    phoneNumber: user.phoneNumber ?? "",
    isActive: true,
    emailConfirmed: true,
    twoFactorEnabled,
    imageUrl,
    locale: user.locale ?? null,
  });
  const sessions = () =>
    ["current", "phone"].map((id, index) => ({
      id,
      userId: user.id,
      userName: `${user.firstName} ${user.lastName}`,
      userEmail: user.email,
      device: index === 0 ? "This browser" : "Phone",
      browser: "Browser",
      browserVersion: "1",
      operatingSystem: "",
      osVersion: null,
      deviceType: index === 0 ? "Desktop" : "Mobile",
      ipAddress: "192.0.2.10",
      createdAt: now(),
      lastActivityAt: now(),
      expiresAt: new Date(Date.now() + 30 * 86_400_000).toISOString(),
      isActive: !revoked.has(id),
      isCurrentSession: index === 0,
    }));

  const routes: Route[] = [
    { method: "GET", pattern: /^\/bff\/session$/, handle: () => json({ isSignedIn: signedIn, tenantSelection: null, twoFactorRequired: false }) },
    {
      method: "POST",
      pattern: /^\/bff\/logout$/,
      handle: () => {
        signInto(false);
        return noContent();
      },
    },
    { method: "POST", pattern: /^\/bff\/client-errors$/, handle: () => noContent() },
    {
      method: "POST",
      pattern: /^\/api\/v1\/identity\/token\/(issue|select|switch)$/,
      handle: ({ url, body }) => {
        // `select` and `switch` only move a person who is signed in already.
        if (url.pathname.endsWith("/issue") && options.signIn) {
          const { email = "", password = "" } = (body ?? {}) as { email?: string; password?: string };
          const result = options.signIn(email, password);
          if (typeof result === "string") return problem(401, result);
          user = result;
          profileVersion += 1;
        }
        signInto(true);
        return json({ tenant: user.tenantId, tenantSelectionRequired: false });
      },
    },
    {
      method: "GET",
      pattern: /^\/api\/v1\/identity\/me$/,
      handle: () =>
        signedIn
          ? json({
              id: user.id,
              tenantId: user.tenantId,
              email: user.email,
              firstName: user.firstName,
              lastName: user.lastName,
              displayName: `${user.firstName} ${user.lastName}`.trim(),
              imageUrl,
              locale: user.locale ?? null,
              roles: user.roles ?? [],
              impersonation: null,
            })
          : problem(401, "Signed out."),
    },
    { method: "GET", pattern: /^\/api\/v1\/identity\/permissions$/, handle: () => json(user.permissions ?? []) },
    { method: "GET", pattern: /^\/api\/v1\/identity\/profile$/, handle: () => json(profile(), { headers: { ETag: `"v${profileVersion}"` } }) },
    {
      method: "PUT",
      pattern: /^\/api\/v1\/identity\/profile$/,
      handle: ({ body }) => {
        const next = (body ?? {}) as Partial<MockUser>;
        user = {
          ...user,
          firstName: next.firstName ?? user.firstName,
          lastName: next.lastName ?? user.lastName,
          phoneNumber: next.phoneNumber ?? user.phoneNumber,
          locale: next.locale ?? user.locale,
        };
        profileVersion += 1;
        return noContent();
      },
    },
    {
      method: "PUT",
      pattern: /^\/api\/v1\/identity\/profile\/image$/,
      handle: ({ body }) => {
        imageUrl = (body as { imageUrl?: string | null } | null)?.imageUrl ?? null;
        profileVersion += 1;
        return noContent();
      },
    },
    { method: "GET", pattern: /^\/api\/v1\/identity\/profile\/tenants$/, handle: () => json([]) },
    { method: "GET", pattern: /^\/api\/v1\/identity\/impersonation\/requests\/mine$/, handle: () => json([]) },
    { method: "POST", pattern: /^\/api\/v1\/identity\/change-password$/, handle: () => noContent() },
    { method: "GET", pattern: /^\/api\/v1\/identity\/sso-links$/, handle: () => json([]) },
    { method: "GET", pattern: /^\/api\/v1\/identity\/sessions\/me$/, handle: () => json(sessions()) },
    {
      method: "POST",
      pattern: /^\/api\/v1\/identity\/sessions\/revoke-all$/,
      handle: () => {
        revoked.add("phone");
        return json({ revokedCount: 1 });
      },
    },
    {
      method: "DELETE",
      pattern: /^\/api\/v1\/identity\/sessions\/[^/]+$/,
      handle: ({ url }) => {
        revoked.add(url.pathname.split("/").at(-1) ?? "");
        return noContent();
      },
    },
    { method: "POST", pattern: /^\/api\/v1\/identity\/2fa\/enroll$/, handle: () => json({ sharedKey: "JBSWY3DPEHPK3PXP", authenticatorUri: "otpauth://totp/Prototype?secret=JBSWY3DPEHPK3PXP" }) },
    {
      method: "POST",
      pattern: /^\/api\/v1\/identity\/2fa\/verify$/,
      // Any six digits are the right code.
      handle: ({ body }) => {
        const ok = /^\d{6}$/.test(String((body as { code?: string } | null)?.code ?? ""));
        if (ok) twoFactorEnabled = true;
        return json({ success: ok });
      },
    },
    {
      method: "POST",
      pattern: /^\/api\/v1\/identity\/2fa\/disable$/,
      handle: () => {
        twoFactorEnabled = false;
        return json({ success: true });
      },
    },
    {
      method: "GET",
      pattern: /^\/api\/v1\/tenants\/me\/status$/,
      handle: () =>
        json({
          id: user.tenantId,
          name: user.tenantName,
          isActive: true,
          validUpto: new Date(Date.now() + 365 * 86_400_000).toISOString(),
          hasConnectionString: false,
          adminEmail: user.email,
          issuer: null,
          plan: "Prototype",
          expiryState: "Active",
          graceEndsUtc: new Date(Date.now() + 372 * 86_400_000).toISOString(),
        }),
    },
    // What the dashboard's overview and shell ask of the billing, auditing and chat modules: an invented plan, and
    // nothing used, billed, logged or written yet.
    {
      method: "GET",
      pattern: /^\/api\/v1\/billing\/subscriptions\/me$/,
      handle: () =>
        json({
          id: "subscription-1",
          tenantId: user.tenantId,
          planId: "plan-1",
          planKey: "Prototype",
          startUtc: new Date(Date.now() - 30 * 86_400_000).toISOString(),
          endUtc: new Date(Date.now() + 335 * 86_400_000).toISOString(),
          status: "Active",
        }),
    },
    { method: "GET", pattern: /^\/api\/v1\/billing\/usage$/, handle: () => json([]) },
    { method: "GET", pattern: /^\/api\/v1\/billing\/limits\/me$/, handle: () => json([]) },
    { method: "GET", pattern: /^\/api\/v1\/billing\/invoices\/me$/, handle: ({ url }) => json(paged([], url)) },
    { method: "GET", pattern: /^\/api\/v1\/audits(\/mine)?$/, handle: ({ url }) => json(paged([], url)) },
    { method: "GET", pattern: /^\/api\/v1\/audits\/summary$/, handle: () => json({ eventsByType: {}, eventsBySeverity: {}, eventsBySource: {}, eventsByTenant: {} }) },
    { method: "GET", pattern: /^\/api\/v1\/audits\/by-correlation\/[^/]+$/, handle: () => json([]) },
    { method: "GET", pattern: /^\/api\/v1\/chat\/channels$/, handle: () => json([]) },
    { method: "GET", pattern: /^\/api\/v1\/translations\/overrides/, handle: () => json({}) },
    { method: "GET", pattern: /^\/api\/v1\/notifications\/unread-count$/, handle: () => json(notifications.filter((n) => n.readAtUtc === null).length) },
    {
      method: "GET",
      pattern: /^\/api\/v1\/notifications\/?$/,
      handle: ({ url }) => {
        const unreadOnly = url.searchParams.get("unreadOnly") === "true";
        return json(
          notifications
            .filter((n) => !unreadOnly || n.readAtUtc === null)
            .map((n) => ({ ...n, title: localized(n.title), body: localized(n.body), link: n.link ?? null, source: n.source ?? "prototype", metadataJson: "{}" })),
        );
      },
    },
    {
      method: "POST",
      pattern: /^\/api\/v1\/notifications\/read-all$/,
      handle: () => {
        const updated = notifications.filter((n) => n.readAtUtc === null).length;
        notifications = notifications.map((n) => ({ ...n, readAtUtc: n.readAtUtc ?? now() }));
        return json({ updated });
      },
    },
    {
      method: "POST",
      pattern: /^\/api\/v1\/notifications\/[^/]+\/read$/,
      handle: ({ url }) => {
        const id = decodeURIComponent(url.pathname.split("/").at(-2) ?? "");
        notifications = notifications.map((n) => (n.id === id ? { ...n, readAtUtc: n.readAtUtc ?? now() } : n));
        return noContent();
      },
    },
    { method: "GET", pattern: /^\/api\/v1\/notifications\/preferences$/, handle: () => json(preferences) },
    {
      method: "PUT",
      pattern: /^\/api\/v1\/notifications\/preferences$/,
      handle: ({ body }) => {
        preferences = { ...preferences, ...(body as Record<string, unknown>) };
        return json(preferences);
      },
    },
  ];

  if (options.theme !== undefined) {
    routes.push(
      { method: "GET", pattern: /^\/api\/v1\/tenants\/theme$/, handle: () => json(theme) },
      {
        method: "PUT",
        pattern: /^\/api\/v1\/tenants\/theme$/,
        handle: ({ body }) => {
          theme = body;
          return noContent();
        },
      },
      {
        method: "POST",
        pattern: /^\/api\/v1\/tenants\/theme\/reset$/,
        handle: () => {
          theme = options.theme;
          return noContent();
        },
      },
    );
  }

  return routes;
}
