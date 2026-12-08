import type { PartyDto } from "../api/types";

/** A party for the tests: a person in an organization, marked do not contact. */
export const ANA: PartyDto = {
  id: "aaaaaaaa-0000-0000-0000-000000000001",
  kind: "Person",
  name: "Ana Example",
  email: "ana@example.test",
  phone: "+386 1 000",
  taxNumber: null,
  addressLine: "Main street 1",
  postalCode: "1000",
  city: "Ljubljana",
  countryCode: "SI",
  language: "sl-SI",
  organizationId: null,
  organizationName: "Example Ltd",
  source: null,
  legalBasisNote: null,
  marketingStatus: "Unknown",
  marketingStatusSetOnUtc: null,
  marketingStatusSetBy: null,
  doNotContact: true,
  doNotContactOnUtc: "2026-12-01T10:00:00Z",
  doNotContactReason: "asked",
  userId: null,
  createdAtUtc: "2026-11-01T10:00:00Z",
  updatedAtUtc: null,
};
