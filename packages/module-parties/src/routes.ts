import type { ComponentType } from "react";
import type { PartiesNamespace } from "./i18n";

/**
 * One page of the module, as a value the product mounts in its own router. `permission` is what the page
 * needs to open; the product hides the route and its menu item without it (`useCan`), and the API checks every call.
 */
export interface PartiesRoute {
  id: PartiesRouteId;
  /** Relative to where the product mounts the module, such as `:partyId`. */
  path: string;
  permission: string;
  namespaces: readonly PartiesNamespace[];
  load: () => Promise<{ default: ComponentType }>;
}

export type PartiesRouteId = "parties" | "party";

export const PARTIES_ROUTES: readonly PartiesRoute[] = [
  { id: "parties", path: "", permission: "Permissions.Parties.Parties.View", namespaces: ["parties"], load: () => import("./pages/PartiesPage") },
  { id: "party", path: ":partyId", permission: "Permissions.Parties.Parties.View", namespaces: ["parties"], load: () => import("./pages/PartyDetailPage") },
];
