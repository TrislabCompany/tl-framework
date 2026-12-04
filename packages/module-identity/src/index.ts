// The module's only entry point (architecture.md, "The client side of a module"): a product imports
// from here and never from a path inside the package.
export { ImpersonationBanner } from "./ImpersonationBanner";
export { IdentityProvider, useIdentityPath, useImpersonationTarget, useSignInHref, useSsoProviders, type IdentityProviderProps, type SsoProvider } from "./IdentityProvider";
export { IDENTITY_ROUTES, type IdentityRoute, type IdentityRouteId } from "./routes";
export { IDENTITY_NAMESPACES, identityTranslations, type IdentityNamespace } from "./i18n";
export * as identityApi from "./api/identity";
export * as sessionsApi from "./api/sessions";
export * as auditsApi from "./api/audits";
export * as signInPolicyApi from "./api/signInPolicy";
export * as ssoLinksApi from "./api/ssoLinks";
export type * from "./api/types";
export type { PagedResponse } from "./api/paged";
