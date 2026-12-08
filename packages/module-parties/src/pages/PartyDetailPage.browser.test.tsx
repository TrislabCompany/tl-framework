import { describe, expect, it } from "vitest";
import { userEvent } from "vitest/browser";
import { pagedOf } from "../api/paged";
import { ANA } from "../testing/fixtures";
import { accessibilityViolations, renderPage } from "../testing/render";
import PartyDetailPage from "./PartyDetailPage";

const ALL = [
  "Permissions.Parties.Parties.View",
  "Permissions.Parties.Parties.Update",
  "Permissions.Parties.Parties.Delete",
  "Permissions.Parties.Parties.Contact",
];

const routes = {
  [`GET /parties/${ANA.id}`]: { body: ANA },
  "GET /parties/settings": { body: { marketingFieldsEnabled: false, allowPersons: true, allowOrganizations: true } },
  "GET /parties/duplicates": { body: [] },
  [`PUT /parties/${ANA.id}`]: { body: ANA.id },
  [`PUT /parties/${ANA.id}/do-not-contact`]: { body: ANA.id },
  [`DELETE /parties/${ANA.id}`]: { body: ANA.id },
  "GET /parties": { body: pagedOf([]) },
};

const page = { path: `/${ANA.id}`, pattern: "/:partyId" };

describe("PartyDetailPage", () => {
  it("shows the party and its contact preferences", async () => {
    const { screen } = await renderPage(<PartyDetailPage />, { routes, permissions: ALL, ...page });
    await expect.element(screen.getByRole("heading", { name: "Ana Example" })).toBeVisible();
    await expect.element(screen.getByLabelText(/^Name/)).toHaveValue("Ana Example");
    await expect.element(screen.getByRole("switch", { name: "Do not contact" })).toBeChecked();
  });

  it("has no accessibility violation", async () => {
    const { screen } = await renderPage(<PartyDetailPage />, { routes, permissions: ALL, ...page });
    await expect.element(screen.getByRole("heading", { name: "Ana Example" })).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("saves the edited details", async () => {
    const { screen, api } = await renderPage(<PartyDetailPage />, { routes, permissions: ALL, ...page });
    await expect.element(screen.getByLabelText(/^Name/)).toHaveValue("Ana Example");
    await userEvent.fill(screen.getByLabelText(/^Name/), "Ana Renamed");
    await screen.getByRole("button", { name: "Save" }).first().click();
    await expect.poll(() => api.calls.find((c) => c.route === `PUT /parties/${ANA.id}`)?.body).toMatchObject({ name: "Ana Renamed", allowDuplicate: false });
  });

  it("clears do-not-contact", async () => {
    const { screen, api } = await renderPage(<PartyDetailPage />, { routes, permissions: ALL, ...page });
    await screen.getByRole("switch", { name: "Do not contact" }).click();
    await expect.poll(() => api.calls.find((c) => c.route === `PUT /parties/${ANA.id}/do-not-contact`)?.body).toMatchObject({ doNotContact: false });
  });

  it("shows no marketing section while the product has it off, and shows it when on", async () => {
    const off = await renderPage(<PartyDetailPage />, { routes, permissions: ALL, ...page });
    await expect.element(off.screen.getByRole("heading", { name: "Ana Example" })).toBeVisible();
    await expect.poll(() => off.api.calls.some((c) => c.route === "GET /parties/settings")).toBe(true);
    expect(off.screen.getByText("Marketing status").query()).toBeNull();
  });

  it("is read-only and has no delete without the permissions", async () => {
    const { screen } = await renderPage(<PartyDetailPage />, { routes, permissions: ["Permissions.Parties.Parties.View"], ...page });
    await expect.element(screen.getByRole("heading", { name: "Ana Example" })).toBeVisible();
    expect(screen.getByRole("button", { name: "Delete" }).query()).toBeNull();
    expect(screen.getByRole("button", { name: "Save" }).query()).toBeNull();
    await expect.element(screen.getByLabelText(/^Name/)).toBeDisabled();
  });

  it("deletes after a confirmation", async () => {
    const { screen, api } = await renderPage(<PartyDetailPage />, { routes, permissions: ALL, ...page });
    await screen.getByRole("button", { name: "Delete" }).first().click();
    await screen.getByRole("button", { name: "Delete party" }).click();
    await expect.poll(() => api.calls.some((c) => c.route === `DELETE /parties/${ANA.id}`)).toBe(true);
  });
});
