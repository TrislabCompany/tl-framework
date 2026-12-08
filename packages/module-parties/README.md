# @trislabcompany/module-parties

The pages of the framework's Parties module, for every product that runs it: the register of the people and organizations a tenant deals with, and a picker other modules' forms use to choose a party.

| Page (`PARTIES_ROUTES`) | Path | Needs | What it does |
| --- | --- | --- | --- |
| `parties` | `` (the mount point) | `Permissions.Parties.Parties.View` | Search and list parties by name, e-mail or organization, filter by type, create one (with the duplicate warning) |
| `party` | `:partyId` | `Permissions.Parties.Parties.View` | One party: edit its details, do-not-contact, the marketing fields (when the product switched them on), the people of an organization, delete |

`PartyPicker` is a search box that returns the chosen party (`onChange(party)`); a module keeps only its `id`, the `PartyId`. It needs the View permission and `PartiesProvider` above it.

The pages are built from framework-ui's UI kit, call the API through the product's BFF with framework-ui's `createApiClient`, never handle a token, and hide what the user's permissions don't allow; the API checks every call again. The rules are tl-framework `.claude/rules/architecture.md`, "The client side of a module".

## Install

```bash
npm install @trislabcompany/framework-ui@<version> @trislabcompany/module-parties@<version> --save-exact
```

Both at the same framework release. Its other peers are the app's React 19, React Router 7 or 8, i18next and react-i18next. It brings TanStack Query.

## Set it up

1. **The styles:** next to framework-ui's.

   ```css
   @import "@trislabcompany/module-parties/tailwind.css";
   ```

2. **The texts:** the namespace `parties` goes into the product's `createFrameworkI18n`. The product's word for a party (client, customer, contact, member) is an override of these texts.

   ```ts
   import { partiesTranslations } from "@trislabcompany/module-parties";

   lazy: { ...productLazy, ...partiesTranslations["en-US"] },
   languages: { "sl-SI": { ...slovenianNamespaces, ...partiesTranslations["sl-SI"] } },
   ```

3. **The routes:** wrap them once in `PartiesProvider` (inside the `SessionProvider`, passing the same `client`), and mount `PARTIES_ROUTES` under the product's prefix, behind `useCan(route.permission)`:

   ```tsx
   <PartiesProvider client={client} basePath="/clients">
     {/* PARTIES_ROUTES.map(route => <Route path={route.path} lazy={...} />) under /clients */}
   </PartiesProvider>
   ```

## Not in it yet

Linking a party to a user account (the API has it, `PUT /parties/{id}/user`), and a party page section where a module adds its own profile: a product composes it next to the page.
