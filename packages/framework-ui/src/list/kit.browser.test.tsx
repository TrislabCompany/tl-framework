import { Users } from "lucide-react";
import { I18nextProvider } from "react-i18next";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import { render } from "vitest-browser-react";
import { accessibilityViolations, englishI18n } from "../testing/browser";
import "../testing/kit.css";
import { Button } from "../ui/Button";
import { Dialog, DialogContent, DialogDescription, DialogTitle } from "../ui/Dialog";
import { EntityDetailBack } from "./EntityDetail";
import { EntityPageHeader, EntityPager, EntitySearch } from "./EntityShell";
import { ErrorBand } from "./ErrorBand";
import { Field } from "./Field";

async function renderIn(language: "en-US" | "sl-SI", ui: React.ReactNode) {
  const app = await englishI18n();
  await app.changeLanguage(language);
  return render(
    <I18nextProvider i18n={app.i18n}>
      <MemoryRouter>{ui}</MemoryRouter>
    </I18nextProvider>,
  );
}

function ListPage() {
  return (
    <main>
      <EntityDetailBack to="/" label="Back to the overview" />
      <EntityPageHeader icon={Users} title="Users" count="12 users">
        <Button>Invite</Button>
      </EntityPageHeader>
      <EntitySearch value="ana" onChange={() => {}} />
      <Field id="email" label="E-mail" required>
        <input id="email" />
      </Field>
      <ErrorBand message="The list didn't load." />
      <EntityPager page={1} totalPages={1200} hasPrev={false} hasNext onPrev={() => {}} onNext={() => {}} />
    </main>
  );
}

describe("the UI kit", () => {
  it("speaks English by default, with the count the page gives", async () => {
    const screen = await renderIn("en-US", <ListPage />);
    await expect.element(screen.getByRole("heading", { name: "Users" })).toBeVisible();
    await expect.element(screen.getByText("12 users")).toBeVisible();
    await expect.element(screen.getByRole("button", { name: "Clear search" })).toBeVisible();
    await expect.element(screen.getByText("Page 1 of 1,200")).toBeVisible();
    await expect.element(screen.getByRole("link", { name: "Back to the overview" })).toHaveAttribute("href", "/");
    expect(await accessibilityViolations(screen.container)).toEqual([]);
  });

  it("speaks Slovenian when the app does, numbers included", async () => {
    const screen = await renderIn("sl-SI", <ListPage />);
    await expect.element(screen.getByRole("button", { name: "Počisti iskanje" })).toBeVisible();
    await expect.element(screen.getByText("Stran 1 od 1200")).toBeVisible();
    await expect.element(screen.getByText("obvezno")).toBeInTheDocument();
    await expect.element(screen.getByText("Napaka ·")).toBeVisible();
    await expect.element(screen.getByRole("button", { name: "Naslednja stran" })).toBeEnabled();
  });

  it("opens a dialog with a labelled close button", async () => {
    const onOpenChange = vi.fn();
    const screen = await renderIn(
      "sl-SI",
      <Dialog open onOpenChange={onOpenChange}>
        <DialogContent>
          <DialogTitle>Povabi uporabnika</DialogTitle>
          <DialogDescription>Pošljemo povabilo.</DialogDescription>
        </DialogContent>
      </Dialog>,
    );
    const dialog = screen.getByRole("dialog", { name: "Povabi uporabnika" });
    await expect.element(dialog).toBeVisible();
    await screen.getByRole("button", { name: "Zapri" }).click();
    expect(onOpenChange).toHaveBeenCalledWith(false);
  });
});
