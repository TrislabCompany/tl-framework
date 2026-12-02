import type { Catalog } from "@trislabcompany/framework-ui";

/**
 * The module's translation namespaces. Each starts with `identity`, so none meets a product's own.
 * A product loads them with its pages (`loadNamespaces(IDENTITY_NAMESPACES)`).
 */
export const IDENTITY_NAMESPACES = [
  "identity",
  "identityRoles",
  "identityGroups",
  "identitySessions",
  "identityAudits",
  "identitySecurity",
  "identityInvitation",
  "identitySignInPolicy",
] as const;

export type IdentityNamespace = (typeof IDENTITY_NAMESPACES)[number];

type Loader = () => Promise<{ default: Catalog }>;

/**
 * Every namespace in every language, one lazy loader each, for `createFrameworkI18n`:
 * `lazy: { ...identityTranslations["en-US"] }` and `languages: { "sl-SI": { ...identityTranslations["sl-SI"] } }`.
 * Each file is its own chunk with a content hash in its name, which the browser caches for a year,
 * and the product's overrides apply over it as over its own namespaces.
 */
export const identityTranslations: Record<"en-US" | "sl-SI", Record<IdentityNamespace, Loader>> = {
  "en-US": {
    identity: () => import("./locales/en-US/identity.json"),
    identityRoles: () => import("./locales/en-US/identityRoles.json"),
    identityGroups: () => import("./locales/en-US/identityGroups.json"),
    identitySessions: () => import("./locales/en-US/identitySessions.json"),
    identityAudits: () => import("./locales/en-US/identityAudits.json"),
    identitySecurity: () => import("./locales/en-US/identitySecurity.json"),
    identityInvitation: () => import("./locales/en-US/identityInvitation.json"),
    identitySignInPolicy: () => import("./locales/en-US/identitySignInPolicy.json"),
  },
  "sl-SI": {
    identity: () => import("./locales/sl-SI/identity.json"),
    identityRoles: () => import("./locales/sl-SI/identityRoles.json"),
    identityGroups: () => import("./locales/sl-SI/identityGroups.json"),
    identitySessions: () => import("./locales/sl-SI/identitySessions.json"),
    identityAudits: () => import("./locales/sl-SI/identityAudits.json"),
    identitySecurity: () => import("./locales/sl-SI/identitySecurity.json"),
    identityInvitation: () => import("./locales/sl-SI/identityInvitation.json"),
    identitySignInPolicy: () => import("./locales/sl-SI/identitySignInPolicy.json"),
  },
};
