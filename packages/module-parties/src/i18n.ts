import type { Catalog } from "@trislabcompany/framework-ui";

/** The module's translation namespaces. Each starts with `parties`, so none meets a product's own. */
export const PARTIES_NAMESPACES = ["parties"] as const;

export type PartiesNamespace = (typeof PARTIES_NAMESPACES)[number];

type Loader = () => Promise<{ default: Catalog }>;

/**
 * Every namespace in every language, one lazy loader each, for `createFrameworkI18n`:
 * `lazy: { ...partiesTranslations["en-US"] }` and `languages: { "sl-SI": { ...partiesTranslations["sl-SI"] } }`.
 * The product's overrides (its word for a party: client, customer, member) apply over these texts.
 */
export const partiesTranslations: Record<"en-US" | "sl-SI", Record<PartiesNamespace, Loader>> = {
  "en-US": { parties: () => import("./locales/en-US/parties.json") },
  "sl-SI": { parties: () => import("./locales/sl-SI/parties.json") },
};
