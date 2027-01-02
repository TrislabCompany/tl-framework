import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { trimTrailingSlashes, type ApiClient } from "@trislabcompany/framework-ui";
import { createContext, useContext, type ReactNode } from "react";
import { setIdentityApiClient } from "./api/http";

export interface IdentityProviderProps {
  /**
   * The client the module's calls go through: the one the product gives its `SessionProvider`, so a
   * 401 reaches the same handler. By default, a client on /api/v1 of the page's own origin.
   */
  client?: ApiClient;
  /** The product's own query cache, when it has one; the module keeps its own otherwise. */
  queryClient?: QueryClient;
  /** Where the product mounts the module's pages (`IDENTITY_ROUTES`), for the links between them. Default `/identity`. */
  basePath?: string;
  /**
   * The single sign-on providers the product's BFF offers (its `Bff:Sso` settings), for the invitation
   * page's "sign in with your organization" button. None by default.
   */
  ssoProviders?: readonly SsoProvider[];
  /** The product's sign-in page, which its BFF serves; the invitation page links to it. Default `/login`. */
  signInPath?: string;
  /**
   * The app an impersonation started on the user page goes to, as the product's BFF names it in
   * `Bff:Impersonation:Targets` (the admin console says `dashboard`): the BFF hands it over with a one-time code, and
   * the browser lands there. Without it, the impersonation stays in this app and the page reloads.
   */
  impersonationTarget?: string;
  children: ReactNode;
}

/** A provider of the product's BFF: `name` as in /bff/sso/{name}/login, `label` as the button shows it. */
export interface SsoProvider {
  name: string;
  label: string;
}

let ownQueryClient: QueryClient | undefined;

function moduleQueryClient(): QueryClient {
  ownQueryClient ??= new QueryClient({
    defaultOptions: { queries: { retry: 1, staleTime: 30_000, refetchOnWindowFocus: false } },
  });
  return ownQueryClient;
}

const BasePathContext = createContext("/identity");
const NO_PROVIDERS: readonly SsoProvider[] = [];
const SsoProvidersContext = createContext<readonly SsoProvider[]>(NO_PROVIDERS);
const SignInPathContext = createContext("/login");
const ImpersonationTargetContext = createContext<string | undefined>(undefined);

/**
 * Wraps the routes of the module's pages, once, inside the product's `SessionProvider` (framework-ui):
 * the pages read the user and the permissions from it, and call the API through `client`.
 */
export function IdentityProvider({ client, queryClient, basePath = "/identity", ssoProviders = NO_PROVIDERS, signInPath = "/login", impersonationTarget, children }: IdentityProviderProps) {
  setIdentityApiClient(client);
  return (
    <BasePathContext.Provider value={trimTrailingSlashes(basePath)}>
      <SsoProvidersContext.Provider value={ssoProviders}>
        <SignInPathContext.Provider value={signInPath}>
          <ImpersonationTargetContext.Provider value={impersonationTarget}>
            <QueryClientProvider client={queryClient ?? moduleQueryClient()}>{children}</QueryClientProvider>
          </ImpersonationTargetContext.Provider>
        </SignInPathContext.Provider>
      </SsoProvidersContext.Provider>
    </BasePathContext.Provider>
  );
}

/** The address of one of the module's pages: `identityPath("users", id)` is `/identity/users/<id>`. */
export function useIdentityPath(): (...segments: string[]) => string {
  const base = useContext(BasePathContext);
  return (...segments) => [base, ...segments.map(encodeURIComponent)].join("/");
}

/** The single sign-on providers the product gave `IdentityProvider`. */
export function useSsoProviders(): readonly SsoProvider[] {
  return useContext(SsoProvidersContext);
}

/** The product's sign-in page, with an optional query: `signInHref({ tenant: "acme" })`. */
export function useSignInHref(): (query?: Record<string, string>) => string {
  const path = useContext(SignInPathContext);
  return (query) => (query && Object.keys(query).length > 0 ? `${path}?${new URLSearchParams(query)}` : path);
}

/** The app an impersonation is handed to (`IdentityProvider`'s `impersonationTarget`), or none. */
export function useImpersonationTarget(): string | undefined {
  return useContext(ImpersonationTargetContext);
}
