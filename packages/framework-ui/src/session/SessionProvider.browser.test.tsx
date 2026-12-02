import { describe, expect, it, vi } from "vitest";
import { render } from "vitest-browser-react";
import { createApiClient } from "../bff/apiClient";
import { Can, SessionProvider, useSession } from "./SessionProvider";

const json = (body: unknown, status = 200) =>
  new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

/** A fake BFF: the session's answer, then /identity/me and /identity/permissions. */
function fakeBff(routes: Record<string, () => Response>) {
  return vi.fn(async (url: RequestInfo | URL) => {
    const path = String(url);
    const answer = routes[path];
    if (!answer) throw new Error(`unexpected call ${path}`);
    return answer();
  }) as unknown as typeof fetch;
}

function Status() {
  const session = useSession();
  return (
    <div>
      <p data-testid="status">{session.status}</p>
      <p data-testid="name">{session.me?.displayName ?? "-"}</p>
      <Can permission="Permissions.Users.View" fallback={<p>no users</p>}>
        <p>users</p>
      </Can>
      <Can permission={["Permissions.Roles.View", "Permissions.Groups.View"]}>
        <p>roles or groups</p>
      </Can>
      <button type="button" onClick={() => void session.signOut()}>
        Sign out
      </button>
    </div>
  );
}

function renderWith(fetch: typeof globalThis.fetch) {
  const client = createApiClient({ fetch });
  return render(
    <SessionProvider client={client} fetch={fetch}>
      <Status />
    </SessionProvider>,
  );
}

const me = { id: "u1", tenantId: "acme", email: "a@acme.com", displayName: "Ana", roles: ["Admin"] };

describe("SessionProvider", () => {
  it("shows what the user's permissions allow, and hides the rest", async () => {
    const screen = await renderWith(
      fakeBff({
        "/bff/session": () => json({ isSignedIn: true, tenantSelection: null, twoFactorRequired: false }),
        "/api/v1/identity/me": () => json(me),
        "/api/v1/identity/permissions": () => json(["Permissions.Groups.View"]),
      }),
    );

    await expect.element(screen.getByTestId("status")).toHaveTextContent("signedIn");
    await expect.element(screen.getByTestId("name")).toHaveTextContent("Ana");
    await expect.element(screen.getByText("no users")).toBeVisible();
    await expect.element(screen.getByText("roles or groups")).toBeVisible();
  });

  it("is signed out without a BFF session, and asks the API nothing", async () => {
    const fetch = fakeBff({ "/bff/session": () => json({ isSignedIn: false, tenantSelection: null, twoFactorRequired: false }) });
    const screen = await renderWith(fetch);
    await expect.element(screen.getByTestId("status")).toHaveTextContent("signedOut");
    expect(fetch).toHaveBeenCalledTimes(1);
  });

  it("waits for the authenticator code of an SSO sign-in", async () => {
    const screen = await renderWith(
      fakeBff({ "/bff/session": () => json({ isSignedIn: false, tenantSelection: null, twoFactorRequired: true }) }),
    );
    await expect.element(screen.getByTestId("status")).toHaveTextContent("pending");
  });

  it("is signed out when the API no longer knows the member", async () => {
    const screen = await renderWith(
      fakeBff({
        "/bff/session": () => json({ isSignedIn: true, tenantSelection: null, twoFactorRequired: false }),
        "/api/v1/identity/me": () => new Response(null, { status: 401 }),
        "/api/v1/identity/permissions": () => json([]),
      }),
    );
    await expect.element(screen.getByTestId("status")).toHaveTextContent("signedOut");
  });

  it("signs out at the BFF, then reads the session again", async () => {
    let signedIn = true;
    const fetch = fakeBff({
      "/bff/session": () => json({ isSignedIn: signedIn, tenantSelection: null, twoFactorRequired: false }),
      "/bff/logout": () => {
        signedIn = false;
        return new Response(null, { status: 204 });
      },
      "/api/v1/identity/me": () => json(me),
      "/api/v1/identity/permissions": () => json(["Permissions.Users.View"]),
    });
    const screen = await renderWith(fetch);
    await expect.element(screen.getByText("users", { exact: true })).toBeVisible();

    await screen.getByRole("button", { name: "Sign out" }).click();

    await expect.element(screen.getByTestId("status")).toHaveTextContent("signedOut");
    await expect.element(screen.getByText("no users")).toBeVisible();
  });

  it("reports an outage, not a sign-out", async () => {
    const fetch = vi.fn(async () => {
      throw new TypeError("Failed to fetch");
    }) as unknown as typeof globalThis.fetch;
    const screen = await renderWith(fetch);
    await expect.element(screen.getByTestId("status")).toHaveTextContent("error");
  });
});
