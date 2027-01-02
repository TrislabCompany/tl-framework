import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { trimTrailingSlashes, type ApiClient } from "@trislabcompany/framework-ui";
import { createContext, useContext, type ReactNode } from "react";
import { setPartiesApiClient } from "./api/http";

export interface PartiesProviderProps {
  /**
   * The client the module's calls go through: the one the product gives its `SessionProvider`, so a
   * 401 reaches the same handler. By default, a client on /api/v1 of the page's own origin.
   */
  client?: ApiClient;
  /** The product's own query cache, when it has one; the module keeps its own otherwise. */
  queryClient?: QueryClient;
  /** Where the product mounts the module's pages (`PARTIES_ROUTES`), for the links between them. Default `/parties`. */
  basePath?: string;
  children: ReactNode;
}

let ownQueryClient: QueryClient | undefined;

function moduleQueryClient(): QueryClient {
  ownQueryClient ??= new QueryClient({
    defaultOptions: { queries: { retry: 1, staleTime: 30_000, refetchOnWindowFocus: false } },
  });
  return ownQueryClient;
}

const BasePathContext = createContext("/parties");

/**
 * Wraps the routes of the module's pages and any `PartyPicker`, once, inside the product's
 * `SessionProvider` (framework-ui): the pages read the permissions from it and call the API through `client`.
 */
export function PartiesProvider({ client, queryClient, basePath = "/parties", children }: PartiesProviderProps) {
  setPartiesApiClient(client);
  return (
    <BasePathContext.Provider value={trimTrailingSlashes(basePath)}>
      <QueryClientProvider client={queryClient ?? moduleQueryClient()}>{children}</QueryClientProvider>
    </BasePathContext.Provider>
  );
}

/** The address of one of the module's pages: `partiesPath("abc")` is `/parties/abc`. */
export function usePartiesPath(): (...segments: string[]) => string {
  const base = useContext(BasePathContext);
  return (...segments) => [base, ...segments.map(encodeURIComponent)].join("/");
}
