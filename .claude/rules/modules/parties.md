---
paths:
  - "src/Modules/Parties/**"
  - "src/Tests/Parties.Tests/**"
  - "src/Tests/Integration.Tests/Tests/Parties/**"
  - "src/Tests/TestHost/Module/TestParty*"
---

# Module: Parties

The register of the people and organizations a tenant deals with (the capability `contacts`, ADR-012): a **party** is a natural person or a legal person, with a name, e-mail, phone, tax number, address and language. Module `Order = 510` (before InvoiceDocuments, which depends on it); routes `/api/v1/parties`; schema `parties`. `TenancyModes.All`.

**Entities / DbContext:** `Party` (`ISoftDeletable`), `PartiesDbContext : BaseDbContext`, so every row is stamped and filtered by tenant in both modes. Enums are stored as strings. `EmailKey` and `TaxNumberKey` are the e-mail upper-cased and the tax number upper-cased without spaces or dashes: the duplicate check compares them. Changes are audited by the Auditing entity interceptor.
**Areas:** list and search, get, create, update, delete, duplicates, settings, marketing, do-not-contact, link to a user. Full list: `Features/v1/` or `/scalar`.

## The rule every other module follows

- **A party is not a user.** `Party.UserId` links to an account only when the person has one (`PUT /parties/{id}/user`, permission `Link`). The user must be an active member of the tenant (checked through `IIdentityService.GetDisplayNameAsync`, 422 otherwise) and is linked to at most one live party per tenant (409; a filtered unique index backs it).
- **Others keep a `PartyId` and read through `Parties.Contracts`.** `IPartyReader` (get, get many, search ids, do-not-contact set) is the only way to read a party; no module queries the `parties` schema (`ModuleBoundaryChecks`). It returns only the current tenant's live parties.
- **A profile is a 1:1 table keyed by `PartyId` in the module that owns it** (InvoiceDocuments' `CustomerProfile`, the test host's `TestPartyProfile`). No foreign key across modules, no column in `Party`, no inheritance. A profile module handles `PartyDeletedIntegrationEvent` (idempotent) to remove its profile; `PartyUpdatedIntegrationEvent` tells it to refresh a copy it keeps. An issued document keeps its own copy of the party.
- **Marketing and do-not-contact stay in the core**, because every module that mails or exports people must respect them: `IPartyReader.GetDoNotContactAsync` returns the parties to leave out.

## Gotchas

- **A natural person belongs to at most one legal person** (`OrganizationId`); a legal person never has one (422); the legal person must exist in the same tenant (404, so a foreign id is indistinguishable from a missing one). Deleting a legal person detaches its people and keeps them.
- **Duplicate warning:** create and update answer 409 with the existing ids when the e-mail or tax number exists in the tenant, unless `allowDuplicate` is true. `GET /parties/duplicates` gives the warning before the save. Another tenant's party is never a duplicate.
- **Search** matches part of the name, e-mail or the legal person's name, case ignored; `%` and `_` typed by the user are text. It is a `LIKE` scan filtered by tenant, fine at 25,000 parties per tenant (lists page at 100 at most).
- **`PartiesOptions`** (section `PartiesOptions`): `MarketingFieldsEnabled` (default false; the marketing endpoint answers 422 while off), `AllowPersons`, `AllowOrganizations` (at least one). The words on screen (client, customer, contact, member) are the product's translations, not the module's.
- **Events:** `PartyUpdatedIntegrationEvent` fires on every change, **create included** (there is no separate created event: a module that holds a copy treats an unknown `PartyId` as new). `PartyDeletedIntegrationEvent` fires on delete.
- **Do-not-contact is the caller's job.** The module only stores and exposes it. InvoiceDocuments' `SendDocument` ignores it on purpose: an invoice or quote is a transactional mail the customer expects, not marketing. A module that sends marketing mail or exports people for it asks `GetDoNotContactAsync` and leaves those out.
- **Deleting is soft** and goes through `PartyChangeUnit`: the change and the outbox event are one transaction.
- **Demo data:** `PartiesDemoData.SeedAsync(PartiesDbContext)` adds five made-up parties to the tenant of the context when it has none; a starter calls it for its demo tenant. The Slovenian demo tax number passes the Slovenian rule pack's check (`SI12345679`), so a host with that rule pack can seed it; a test checks every Slovenian one (the other countries' numbers are not checked). `PartiesDbInitializer.SeedAsync` seeds nothing.
- **Not here:** a limit of parties per plan (needs SubscriptionsUsage, which is multi-tenant only), export and erasure of one person across modules (`gdpr-data-rights`), import (`document-import`), merging duplicates.
- **The client package** is `packages/module-parties` (`@trislabcompany/module-parties`): the list and party pages, `PartyPicker`, the `parties` translation namespace. Permission names in `PARTIES_ROUTES` must match `PartiesPermissions` (`Permissions.Parties.Parties.*`). A UI for linking a user is not in it yet.
