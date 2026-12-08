import { apiFetch } from "./http";
import type { PagedResponse } from "./paged";
import type {
  CreatePartyInput,
  MarketingStatus,
  PartiesSettingsDto,
  PartyDto,
  PartyInput,
  SearchPartiesParams,
} from "./types";

const BASE = "/parties";

function query(values: Record<string, string | number | undefined>): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(values)) {
    if (value !== undefined && value !== "") params.set(key, String(value));
  }
  const text = params.toString();
  return text ? `?${text}` : "";
}

export function searchParties(params: SearchPartiesParams = {}): Promise<PagedResponse<PartyDto>> {
  return apiFetch(`${BASE}${query({ ...params })}`);
}

export function getParty(id: string): Promise<PartyDto> {
  return apiFetch(`${BASE}/${encodeURIComponent(id)}`);
}

export function getPartiesSettings(): Promise<PartiesSettingsDto> {
  return apiFetch(`${BASE}/settings`);
}

/** The parties that already have this e-mail or tax number (for the warning before a save). */
export function findDuplicates(email: string | undefined, taxNumber: string | undefined, excludePartyId?: string): Promise<PartyDto[]> {
  return apiFetch(`${BASE}/duplicates${query({ email: email?.trim(), taxNumber: taxNumber?.trim(), excludePartyId })}`);
}

/** Creates a party; resolves with its id (the `PartyId`). */
export function createParty(input: CreatePartyInput): Promise<string> {
  return apiFetch(BASE, { method: "POST", body: input });
}

export function updateParty(id: string, input: PartyInput): Promise<string> {
  return apiFetch(`${BASE}/${encodeURIComponent(id)}`, { method: "PUT", body: input });
}

export function deleteParty(id: string): Promise<string> {
  return apiFetch(`${BASE}/${encodeURIComponent(id)}`, { method: "DELETE" });
}

export function setDoNotContact(id: string, doNotContact: boolean, reason?: string): Promise<string> {
  return apiFetch(`${BASE}/${encodeURIComponent(id)}/do-not-contact`, { method: "PUT", body: { doNotContact, reason } });
}

export function setMarketing(id: string, input: { source?: string; legalBasisNote?: string; marketingStatus: MarketingStatus }): Promise<string> {
  return apiFetch(`${BASE}/${encodeURIComponent(id)}/marketing`, { method: "PUT", body: input });
}
