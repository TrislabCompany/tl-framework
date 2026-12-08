// The shapes of /api/v1/parties, matching Modules.Parties.Contracts (PartyDto and the requests).
export type PartyKind = "Person" | "Organization";
export type MarketingStatus = "Unknown" | "OptedIn" | "OptedOut";

export interface PartyDto {
  id: string;
  kind: PartyKind;
  name: string;
  email: string | null;
  phone: string | null;
  taxNumber: string | null;
  addressLine: string | null;
  postalCode: string | null;
  city: string | null;
  countryCode: string | null;
  language: string | null;
  organizationId: string | null;
  organizationName: string | null;
  source: string | null;
  legalBasisNote: string | null;
  marketingStatus: MarketingStatus;
  marketingStatusSetOnUtc: string | null;
  marketingStatusSetBy: string | null;
  doNotContact: boolean;
  doNotContactOnUtc: string | null;
  doNotContactReason: string | null;
  userId: string | null;
  createdAtUtc: string;
  updatedAtUtc: string | null;
}

/** What a product switched on for its parties (`GET /parties/settings`). */
export interface PartiesSettingsDto {
  marketingFieldsEnabled: boolean;
  allowPersons: boolean;
  allowOrganizations: boolean;
}

/** The register fields of a party: what the create and update calls take. */
export interface PartyInput {
  name: string;
  email?: string;
  phone?: string;
  taxNumber?: string;
  addressLine?: string;
  postalCode?: string;
  city?: string;
  countryCode?: string;
  language?: string;
  organizationId?: string | null;
  /** True when the user chose to save although the e-mail or tax number exists. */
  allowDuplicate?: boolean;
}

export interface CreatePartyInput extends PartyInput {
  kind: PartyKind;
}

export interface SearchPartiesParams {
  search?: string;
  kind?: PartyKind;
  organizationId?: string;
  pageNumber?: number;
  pageSize?: number;
}
