import { apiFetch } from "./http";
import type { SsoLinksDto } from "./types";

/** The signed-in user's linked sign-ins and the providers the API trusts (`GET /identity/sso-links`). */
export function getMySsoLinks(): Promise<SsoLinksDto> {
  return apiFetch<SsoLinksDto>("/identity/sso-links");
}

/**
 * Removes a linked sign-in (`DELETE /identity/sso-links/{provider}`). Every session it signed in ends, this one too
 * when it did, and the provider no longer links the account by e-mail until the user links it again. The server
 * answers 409 when a tenant of the user requires the provider. Linking goes through the BFF, never this client:
 * framework-ui's `linkSsoProvider`.
 */
export async function removeSsoLink(provider: string): Promise<void> {
  await apiFetch<unknown>(`/identity/sso-links/${encodeURIComponent(provider)}`, { method: "DELETE" });
}
