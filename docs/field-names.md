# Shared field names

ADR-032 (tl-product-ideas): the same thing has the same name in the framework, the starters and every product. Before a data model uses a field, look here; reuse the name and kind of value, or add a row in the same pull request that adds the field. A field that is specific to one product stays in that product's `data-model.md` and is added here only when a second module needs it.

Kinds of value: text, number, money, date, date and time, yes/no, a choice from a list, a link to another record. The code type is the module's choice; the kind is what a person sees.

| Name | Kind | Meaning |
| --- | --- | --- |
| `Name` | text | What a person calls the record; a required text of at most 200 characters |
| `Email` | text | An e-mail address, stored as typed and compared in lower case |
| `Phone` | text | A phone number with the country code |
| `TaxNumber` | text | The tax or VAT number of a person or company; its format is checked by the country rule pack |
| `AddressLine` | text | Street and house number |
| `PostalCode` | text | Postal code |
| `City` | text | City or town |
| `CountryCode` | choice | Two-letter ISO 3166 country code |
| `Language` | choice | Two-letter ISO 639 language of the person's messages |
| `Amount` | money | A number with a currency; stored as amount and `CurrencyCode` together |
| `CurrencyCode` | choice | Three-letter ISO 4217 currency code |
| `PartyId` | link | The person or organization in the Parties module; a module's own data about a party is a profile keyed by it |
| `OrganizationId` | link | The organization a person belongs to |
| `TenantId` | link | The tenant (customer) that owns the record |
| `CreatedOnUtc`, `LastModifiedOnUtc` | date and time | When the record was created and last changed, in UTC |
| `CreatedBy`, `LastModifiedBy` | link | The user who created and last changed the record |
| `IsDeleted`, `DeletedOnUtc`, `DeletedBy` | yes/no, date and time, link | Soft delete: whether, when and by whom |
| `Source` | text | Where the record came from (an import, a form, a person) |
