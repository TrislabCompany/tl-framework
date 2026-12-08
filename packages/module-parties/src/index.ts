// The module's only entry point (architecture.md, "The client side of a module"): a product imports
// from here and never from a path inside the package.
export { PartiesProvider, usePartiesPath, type PartiesProviderProps } from "./PartiesProvider";
export { PartyPicker, type PartyPickerProps } from "./components/PartyPicker";
export { PARTIES_ROUTES, type PartiesRoute, type PartiesRouteId } from "./routes";
export { PARTIES_NAMESPACES, partiesTranslations, type PartiesNamespace } from "./i18n";
export * as partiesApi from "./api/parties";
export type * from "./api/types";
export type { PagedResponse } from "./api/paged";
