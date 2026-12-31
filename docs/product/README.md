# What the framework gives a product

This page says what a product built on the framework can do for its users. It is for people who use, sell or decide about such a product. Every pull request that changes what a user can see updates it. How it works is in [the other pages](../modules.md).

The framework is not an app on its own. A product is made from one of two starters: one for many customers (SaaS), one for a single organisation (webapp).

## Two kinds of product

| Kind | Who uses one installation | What differs |
| --- | --- | --- |
| SaaS | Many customer organisations, each with its own space (a *tenant*) that no other can see | Has plans, subscriptions, limits and a console for the product's own staff |
| Webapp | One organisation | No sign-up, plans or limits, and nothing to choose at sign-in |

## Who uses it

| Role | What they do |
| --- | --- |
| Product admin | The staff of whoever runs the product. In a SaaS, creates and manages customers, plans and invoices |
| Tenant admin | Runs one organisation: its people, roles, settings and data |
| User | Works in their organisation with what their role allows |
| Machine | Another system that calls the product with a key, never signing in as a person |

## Signing in

- **E-mail and password,** with an optional second step: a code from an authenticator app.
- **Single sign-on** with a company account, when the product has set it up. An organisation can require it for all its members.
- **One account, several organisations** (SaaS): a user picks which one to open, and can switch.
- **Joining** is by invitation: the person gets an e-mail and sets their own password. A product can build a sign-up screen for people who register themselves; the starters have none.
- **Forgotten password:** a one-time link by e-mail.
- **Sessions:** a user sees where they are signed in and can end any of those sessions. An admin can do the same for the organisation.

## People and permissions

- **Roles** decide what a person may do. An admin makes roles and picks their permissions.
- **Groups** collect users.
- **Keys for machines:** a named service account with roles and keys. A key is shown once, expires and can be revoked.
- **Support access** (SaaS): the product's staff may look into a user's account to help. It is read-only, needs that user's approval and is recorded.

## Customers, plans and billing (SaaS only)

- The product admin creates a customer, which is then set up automatically; they can deactivate, renew or change its plan.
- A customer whose term has ended keeps access for a grace period (7 days unless the product sets another) and is warned by e-mail before and after.
- Plans set a price, a term and the limits on what the product counts. A customer sees its usage against its limits.
- Invoices are issued by the product admin and marked paid by hand. **There is no online payment.**
- A customer can have a prepaid balance for WhatsApp messaging and ask for a top-up, which the product admin approves or rejects. Sending the messages is not part of the framework.
- Each customer can set its own colours and logo.

## Ready-made business features

A product includes the ones it needs. The starters have screens for only part of what is listed here; see each starter's product page.

| Feature | What a user can do | Limits |
| --- | --- | --- |
| People and companies | Keep a register of the people and companies the organisation deals with; search it; be warned about duplicates; mark who must not be contacted | No import and no merging of duplicates |
| Invoices and documents | Make quotes, pro formas, invoices, credit notes and advance invoices; get a PDF, send it by e-mail, mark it paid, export for the accountant | An issued document cannot be changed; numbers have no gaps. Each country's tax rules are a separate add-on; Slovenia is the only one |
| Files | Upload and download files, keep them private or share them inside the organisation, restore a deleted one | |
| Notifications | An inbox in the app that updates by itself | No push notifications |
| Audit trail | See who did what and when: sign-ins, changes and errors. A user can see their own entries | Entries cannot be edited |
| Webhooks | Have the product tell another system when something happens | |
| Translations | The product admin changes texts without a new release | A change can take a couple of minutes to show everywhere |

## Languages

The screens and e-mails are in English and Slovenian.
