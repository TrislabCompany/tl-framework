import { apiFetch } from "./http";
import type { SignInPolicyDto } from "./types";

/** The tenant's sign-in policy and the single sign-on providers the product offers (`GET /identity/sign-in-policy`). */
export function getSignInPolicy(): Promise<SignInPolicyDto> {
  return apiFetch<SignInPolicyDto>("/identity/sign-in-policy");
}

/**
 * Requires members to sign in through one provider, or `null` to allow any sign-in again
 * (`PUT /identity/sign-in-policy`). The server answers 409 unless the caller's own session was signed in by that
 * provider, and 400 for a provider the product doesn't offer.
 */
export async function setSignInPolicy(requiredSsoProvider: string | null): Promise<void> {
  await apiFetch<unknown>("/identity/sign-in-policy", { method: "PUT", body: { requiredSsoProvider } });
}
