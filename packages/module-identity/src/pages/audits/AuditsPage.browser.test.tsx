import { describe, expect, it } from "vitest";
import { accessibilityViolations, renderPage } from "../../testing/render";
import type { AuditDetailDto } from "../../api/audits";
import type { AuditSummaryDto } from "../../api/types";
import { identityTranslations } from "../../i18n";
import AuditsPage from "./AuditsPage";

const ROW: AuditSummaryDto = {
  id: "aaaaaaaa-0000-0000-0000-000000000001",
  occurredAtUtc: new Date().toISOString(),
  eventType: "Security",
  severity: "Warning",
  tenantId: "acme",
  userId: "11111111-1111-1111-1111-111111111111",
  userName: "Ada Admin",
  traceId: "trace-1",
  correlationId: "corr-1",
  requestId: "req-1",
  source: "Identity.SignIn",
  tags: 0,
};

const DETAIL: AuditDetailDto = { ...ROW, receivedAtUtc: new Date().toISOString(), spanId: "span-1", payload: { ok: true } };

const routes = {
  "GET /audits": { body: { items: [ROW], pageNumber: 1, pageSize: 25, totalCount: 1, totalPages: 1 } },
  "GET /audits/summary": {
    body: { eventsByType: { Security: 1 }, eventsBySeverity: { Warning: 1 }, eventsBySource: { "Identity.SignIn": 1 }, eventsByTenant: {} },
  },
  [`GET /audits/${ROW.id}`]: { body: DETAIL },
};

describe("AuditsPage", () => {
  it("shows the events of the window", async () => {
    const { screen } = await renderPage(<AuditsPage />, { routes });
    await expect.element(screen.getByRole("heading", { name: "Audit trail" })).toBeVisible();
    await expect.element(screen.getByText("Ada Admin").first()).toBeInTheDocument();
    expect(await accessibilityViolations()).toEqual([]);
  });

  it("asks for the list in the chosen window, hiding system activity by default", async () => {
    const { screen, api } = await renderPage(<AuditsPage />, { routes });
    await expect.element(screen.getByText("Ada Admin").first()).toBeInTheDocument();
    const call = api.calls.find((c) => c.route === "GET /audits");
    expect(call?.url.searchParams.get("ExcludeEventType")).toBe("Activity");
    expect(call?.url.searchParams.get("PageSize")).toBe("25");
  });

  it("speaks Slovenian", async () => {
    const { screen, i18n } = await renderPage(<AuditsPage />, { routes });
    // The harness switches the language before it loads the namespaces, so load this page's catalog here.
    i18n.addResourceBundle("sl-SI", "identityAudits", (await identityTranslations["sl-SI"].identityAudits()).default, true, true);
    await i18n.changeLanguage("sl-SI");
    await expect.element(screen.getByRole("heading", { name: "Revizijska sled" })).toBeVisible();
  });
});
