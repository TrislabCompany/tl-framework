import { useSession } from "@trislabcompany/framework-ui";
import { describe, expect, it } from "vitest";
import { useTranslation } from "react-i18next";
import { accessibilityViolations, renderPage } from "./render";

function Probe() {
  const { status, can } = useSession();
  const { t } = useTranslation("identityRoles");
  return (
    <main>
      <h1>{status}</h1>
      <p>{can("Permissions.Users.View") ? "can view" : "cannot view"}</p>
      <p>{t("title", { defaultValue: "no title" })}</p>
    </main>
  );
}

describe("the test harness", () => {
  it("signs in, reads the permissions and loads the module's texts", async () => {
    const { screen } = await renderPage(<Probe />, { permissions: ["Permissions.Users.View"] });
    await expect.element(screen.getByRole("heading", { name: "signedIn" })).toBeVisible();
    await expect.element(screen.getByText("can view")).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });
});
