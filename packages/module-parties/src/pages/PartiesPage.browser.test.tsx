import { describe, expect, it } from "vitest";
import { userEvent } from "vitest/browser";
import { pagedOf } from "../api/paged";
import { ANA } from "../testing/fixtures";
import { accessibilityViolations, renderPage } from "../testing/render";
import PartiesPage from "./PartiesPage";

const permissions = ["Permissions.Parties.Parties.View", "Permissions.Parties.Parties.Create"];

const routes = {
  "GET /parties": { body: pagedOf([ANA]) },
  "GET /parties/duplicates": { body: [] },
  "POST /parties": { body: "new-id" },
};

describe("PartiesPage", () => {
  it("lists the parties with their contact data and flags", async () => {
    const { screen } = await renderPage(<PartiesPage />, { routes, permissions });
    await expect.element(screen.getByRole("heading", { name: "Parties" })).toBeVisible();
    await expect.element(screen.getByRole("link", { name: /Ana Example/ })).toBeVisible();
    await expect.element(screen.getByText("ana@example.test")).toBeVisible();
    await expect.element(screen.getByText("Do not contact")).toBeVisible();
  });

  it("has no accessibility violation", async () => {
    const { screen } = await renderPage(<PartiesPage />, { routes, permissions });
    await expect.element(screen.getByRole("link", { name: /Ana Example/ })).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("searches the register by what the user types", async () => {
    const { screen, api } = await renderPage(<PartiesPage />, { routes, permissions });
    await expect.element(screen.getByRole("link", { name: /Ana Example/ })).toBeVisible();
    await userEvent.fill(screen.getByPlaceholder(/Search by name/), "ana");
    await expect.poll(() => api.calls.some((c) => c.route === "GET /parties" && c.url.searchParams.get("search") === "ana")).toBe(true);
  });

  it("creates a party after the duplicate check finds nothing", async () => {
    const { screen, api } = await renderPage(<PartiesPage />, { routes, permissions });
    await expect.element(screen.getByRole("link", { name: /Ana Example/ })).toBeVisible();
    await screen.getByRole("button", { name: "New party" }).first().click();
    await userEvent.fill(screen.getByLabelText(/Name/), "Marko Sample");
    await screen.getByRole("button", { name: "Create party" }).click();
    await expect.poll(() => api.calls.find((c) => c.route === "POST /parties")?.body).toMatchObject({ kind: "Person", name: "Marko Sample", allowDuplicate: false });
  });

  it("warns about a duplicate and saves only when the user insists", async () => {
    const { screen, api } = await renderPage(<PartiesPage />, {
      routes: { ...routes, "GET /parties/duplicates": { body: [ANA] } },
      permissions,
    });
    await expect.element(screen.getByRole("link", { name: /Ana Example/ })).toBeVisible();
    await screen.getByRole("button", { name: "New party" }).first().click();
    await userEvent.fill(screen.getByLabelText(/Name/), "Ana Again");
    await userEvent.fill(screen.getByLabelText(/E-mail/), "ana@example.test");
    await screen.getByRole("button", { name: "Create party" }).click();
    await expect.element(screen.getByText("This may already exist")).toBeVisible();
    expect(api.calls.some((c) => c.route === "POST /parties")).toBe(false);
    await screen.getByRole("button", { name: "Save anyway" }).click();
    await expect.poll(() => api.calls.find((c) => c.route === "POST /parties")?.body).toMatchObject({ allowDuplicate: true });
  });

  it("hides the create button without the permission", async () => {
    const { screen, api } = await renderPage(<PartiesPage />, { routes, permissions: ["Permissions.Parties.Parties.View"] });
    await expect.element(screen.getByRole("link", { name: /Ana Example/ })).toBeVisible();
    await expect.poll(() => api.calls.some((c) => c.route === "GET /identity/permissions")).toBe(true);
    expect(screen.getByRole("button", { name: "New party" }).query()).toBeNull();
  });
});
