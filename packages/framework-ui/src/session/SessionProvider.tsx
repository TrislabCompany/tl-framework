// Who is signed in, and what they may do, for every page and module package of a front end. It reads the BFF's
// session, then `/identity/me` and `/identity/permissions` (the token carries only ids, ADR-015). A page hides what
// the permissions don't allow; the API still checks every call.

import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { ApiError, type ApiClient } from "../bff/apiClient";
import { getBffSession, signOut as bffSignOut, type BffSession } from "../bff/bffSession";

/** `/identity/me`: the signed-in user in the session's tenant. */
export interface Me {
  id: string;
  tenantId: string;
  email: string;
  firstName?: string | null;
  lastName?: string | null;
  displayName: string;
  imageUrl?: string | null;
  locale?: string | null;
  roles: string[];
  /** Set while a product admin looks in as this user (read only, ADR-015). */
  impersonation?: { actorUserId: string; actorTenantId: string; actorDisplayName: string } | null;
}

export type SessionStatus =
  /** The first read hasn't answered yet. */
  | "loading"
  | "signedOut"
  /** An SSO sign-in waits for its authenticator code or a tenant choice (`bff`). */
  | "pending"
  | "signedIn"
  /** The BFF or the API couldn't be reached; `refresh` tries again. */
  | "error";

export interface SessionState {
  status: SessionStatus;
  me: Me | null;
  permissions: ReadonlySet<string>;
  /** The BFF's answer, for the pending steps of an SSO sign-in. */
  bff: BffSession | null;
  error: ApiError | null;
  /** True when the user holds the permission (`Permissions.Users.View`). */
  can: (permission: string) => boolean;
  /** Reads the session again: after a sign-in, a tenant switch, or the realtime notice that the user's info changed. */
  refresh: () => Promise<void>;
  /** Signs out at the BFF, which revokes the session, then reads the session again. */
  signOut: () => Promise<void>;
}

const SessionContext = createContext<SessionState | null>(null);

export interface SessionProviderProps {
  /** The API client of the front end (`createApiClient`). */
  client: ApiClient;
  children: ReactNode;
  /** For tests: the fetch the BFF routes use. */
  fetch?: typeof fetch;
}

const NONE: ReadonlySet<string> = new Set();

export function SessionProvider({ client, children, fetch: fetchImpl }: SessionProviderProps) {
  const [state, setState] = useState<Omit<SessionState, "can" | "refresh" | "signOut">>({
    status: "loading",
    me: null,
    permissions: NONE,
    bff: null,
    error: null,
  });
  // Only the newest read may set the state: a slow answer from before a sign-out must not sign the user back in.
  const latest = useRef(0);

  const refresh = useCallback(async () => {
    const read = ++latest.current;
    const apply = (next: typeof state) => {
      if (read === latest.current) setState(next);
    };
    try {
      const bff = await getBffSession({ fetch: fetchImpl });
      if (!bff.isSignedIn) {
        const pending = bff.twoFactorRequired || bff.tenantSelection !== null;
        apply({ status: pending ? "pending" : "signedOut", me: null, permissions: NONE, bff, error: null });
        return;
      }
      const [me, permissions] = await Promise.all([
        client.get<Me>("/identity/me"),
        client.get<string[]>("/identity/permissions"),
      ]);
      apply({ status: "signedIn", me, permissions: new Set(permissions), bff, error: null });
    } catch (error) {
      if (error instanceof ApiError && error.status === 401) {
        apply({ status: "signedOut", me: null, permissions: NONE, bff: null, error: null });
        return;
      }
      apply({
        status: "error",
        me: null,
        permissions: NONE,
        bff: null,
        error: error instanceof ApiError ? error : new ApiError(0, String(error)),
      });
    }
  }, [client, fetchImpl]);

  const signOut = useCallback(async () => {
    try {
      await bffSignOut({ fetch: fetchImpl });
    } finally {
      await refresh();
    }
  }, [fetchImpl, refresh]);

  useEffect(() => {
    void refresh();
  }, [refresh]);

  const value = useMemo<SessionState>(
    () => ({ ...state, can: (permission) => state.permissions.has(permission), refresh, signOut }),
    [state, refresh, signOut],
  );
  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>;
}

/** The session of the nearest `SessionProvider`. */
export function useSession(): SessionState {
  const session = useContext(SessionContext);
  if (!session) throw new Error("useSession needs a SessionProvider above it.");
  return session;
}

/** True when the signed-in user holds the permission. */
export function useCan(permission: string): boolean {
  return useSession().can(permission);
}

/** Shows its children only to a user who holds the permission (or any of them); the API still checks. */
export function Can({
  permission,
  children,
  fallback = null,
}: {
  permission: string | readonly string[];
  children: ReactNode;
  fallback?: ReactNode;
}) {
  const { can } = useSession();
  const allowed = typeof permission === "string" ? can(permission) : permission.some(can);
  return <>{allowed ? children : fallback}</>;
}
