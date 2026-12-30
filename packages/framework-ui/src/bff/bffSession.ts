// The BFF's own routes (`/bff/...`, tl-framework `src/BuildingBlocks/Bff`): the session, sign-out and single
// sign-on. A password sign-in goes through the API client (`/identity/token/issue`): the BFF keeps the answer's
// tokens and sends the browser the rest.

import { apiErrorFrom, asApiError, CSRF_HEADER } from "./apiClient";

/** What `/bff/session` says about this browser. */
export interface BffSession {
  isSignedIn: boolean;
  /** A product admin is looking in as a user (read only, ADR-015); the BFF holds the impersonation's token. */
  impersonating: boolean;
  /** After an SSO sign-in, a user with several tenants and no default chooses one (`/identity/token/select`). */
  tenantSelection: unknown;
  /** After an SSO sign-in, an account with an authenticator app gives its code (`submitSsoTwoFactor`). */
  twoFactorRequired: boolean;
}

export interface BffOptions {
  fetch?: typeof fetch;
}

/** Reads the session; signed out when the BFF has none, or it expired. */
export async function getBffSession(options: BffOptions = {}): Promise<BffSession> {
  let response: Response;
  try {
    response = await (options.fetch ?? fetch)("/bff/session", {
      headers: { Accept: "application/json" },
      credentials: "same-origin",
      cache: "no-store",
    });
  } catch (error) {
    throw asApiError(error);
  }
  if (!response.ok) throw await apiErrorFrom("GET", "/bff/session", response);
  const body = (await response.json()) as Partial<BffSession>;
  return {
    isSignedIn: body.isSignedIn === true,
    impersonating: body.impersonating === true,
    tenantSelection: body.tenantSelection ?? null,
    twoFactorRequired: body.twoFactorRequired === true,
  };
}

/** Signs out: the BFF revokes the session at the API and clears its cookie. */
export async function signOut(options: BffOptions = {}): Promise<void> {
  let response: Response;
  try {
    response = await (options.fetch ?? fetch)("/bff/logout", {
      method: "POST",
      headers: { [CSRF_HEADER]: "1" },
      credentials: "same-origin",
    });
  } catch (error) {
    throw asApiError(error);
  }
  if (!response.ok) throw await apiErrorFrom("POST", "/bff/logout", response);
}

/** The answer of an SSO sign-in that waited for its authenticator code. */
export interface SsoTwoFactorResult {
  isSignedIn: boolean;
  tenantSelection?: unknown;
}

/** Sends the authenticator code of an SSO sign-in that waits for it. */
export async function submitSsoTwoFactor(code: string, options: BffOptions = {}): Promise<SsoTwoFactorResult> {
  let response: Response;
  try {
    response = await (options.fetch ?? fetch)("/bff/sso/two-factor", {
      method: "POST",
      headers: { "Content-Type": "application/json", Accept: "application/json", [CSRF_HEADER]: "1" },
      credentials: "same-origin",
      body: JSON.stringify({ code }),
    });
  } catch (error) {
    throw asApiError(error);
  }
  if (!response.ok) throw await apiErrorFrom("POST", "/bff/sso/two-factor", response);
  return (await response.json()) as SsoTwoFactorResult;
}

/** A path on this origin, or `/`: the BFF refuses any other return address too. */
function localPath(returnUrl: string | undefined): string {
  return returnUrl && returnUrl.startsWith("/") && !returnUrl.startsWith("//") && !returnUrl.startsWith("/\\")
    ? returnUrl
    : "/";
}

/** The address that starts a provider's sign-in; open it as a full page (`window.location.assign`). */
export function ssoLoginUrl(provider: string, options: { returnUrl?: string; tenant?: string } = {}): string {
  const query = new URLSearchParams({ returnUrl: localPath(options.returnUrl) });
  if (options.tenant) query.set("tenant", options.tenant);
  return `/bff/sso/${encodeURIComponent(provider)}/login?${query.toString()}`;
}

/**
 * Accepts an invitation with a provider's sign-in. The token goes in a posted form, never in a URL (histories,
 * logs, traces); the provider's sign-in must then be the invited account's.
 */
export function acceptInvitationBySso(
  provider: string,
  invitation: string,
  options: { returnUrl?: string; document?: Document } = {},
): void {
  postForm(options.document ?? document, `/bff/sso/${encodeURIComponent(provider)}/login`, {
    invitation,
    returnUrl: localPath(options.returnUrl),
  });
}

/**
 * Links a provider to the signed-in user's account: the provider's sign-in runs, and the browser comes back to
 * `returnUrl`, with `?ssoError=<code>` when the API refused (such as `Identity.SsoLinkEmailMismatch`). A posted form,
 * so the BFF sees the session cookie, which a post from another site never carries.
 */
export function linkSsoProvider(provider: string, options: { returnUrl?: string; document?: Document } = {}): void {
  postForm(options.document ?? document, `/bff/sso/${encodeURIComponent(provider)}/link`, {
    returnUrl: localPath(options.returnUrl),
  });
}

/**
 * Hands the running impersonation to another app of the product (the admin console's to the dashboard), without a
 * token in the browser: the BFF asks the API for a one-time code, and the browser posts it, in a form, to the other
 * app's BFF, which redeems it with the API and starts its own session there. `target` names an app the BFF is
 * configured to hand over to (`Bff:Impersonation:Targets`); the page never names an address.
 */
export async function handOffImpersonation(
  target: string,
  options: BffOptions & { document?: Document } = {},
): Promise<void> {
  let response: Response;
  try {
    response = await (options.fetch ?? fetch)("/bff/impersonation/handoff", {
      method: "POST",
      headers: { "Content-Type": "application/json", Accept: "application/json", [CSRF_HEADER]: "1" },
      credentials: "same-origin",
      body: JSON.stringify({ target }),
    });
  } catch (error) {
    throw asApiError(error);
  }
  if (!response.ok) throw await apiErrorFrom("POST", "/bff/impersonation/handoff", response);
  const { url, code } = (await response.json()) as { url: string; code: string };
  postForm(options.document ?? document, url, { code });
}

function postForm(doc: Document, action: string, fields: Record<string, string>): void {
  const form = doc.createElement("form");
  form.method = "POST";
  form.action = action;
  form.hidden = true;
  for (const [name, value] of Object.entries(fields)) {
    const input = doc.createElement("input");
    input.type = "hidden";
    input.name = name;
    input.value = value;
    form.appendChild(input);
  }
  doc.body.appendChild(form);
  form.submit();
}

/** The code of a failed SSO sign-in the BFF sent back in `?ssoError=`, such as `Identity.SsoRequired`. */
export function readSsoError(search: string): string | undefined {
  return new URLSearchParams(search).get("ssoError") ?? undefined;
}
