import { describe, expect, it } from "vitest";
import { userEvent } from "vitest/browser";
import { useState } from "react";
import { pagedOf } from "../api/paged";
import type { PartyDto } from "../api/types";
import { ANA } from "../testing/fixtures";
import { accessibilityViolations, renderPage } from "../testing/render";
import { PartyPicker } from "./PartyPicker";

function Harness({ onPick }: { onPick: (party: PartyDto | null) => void }) {
  const [value, setValue] = useState<string | null>(null);
  return (
    <PartyPicker
      label="Customer"
      value={value}
      onChange={(party) => {
        setValue(party?.id ?? null);
        onPick(party);
      }}
    />
  );
}

const routes = {
  "GET /parties": { body: pagedOf([ANA]) },
  [`GET /parties/${ANA.id}`]: { body: ANA },
};

describe("PartyPicker", () => {
  it("searches the register and hands back the chosen party", async () => {
    const picked: (PartyDto | null)[] = [];
    const { screen, api } = await renderPage(<Harness onPick={(p) => picked.push(p)} />, { routes, permissions: ["Permissions.Parties.Parties.View"] });
    await userEvent.fill(screen.getByRole("combobox", { name: "Customer" }), "ana");
    await expect.poll(() => api.calls.some((c) => c.route === "GET /parties" && c.url.searchParams.get("search") === "ana")).toBe(true);
    await screen.getByRole("option", { name: /Ana Example/ }).getByRole("button").click();
    expect(picked.at(-1)?.id).toBe(ANA.id);
    await expect.element(screen.getByRole("button", { name: "Clear the choice" })).toBeVisible();
  });

  it("has no accessibility violation", async () => {
    const { screen } = await renderPage(<Harness onPick={() => undefined} />, { routes, permissions: ["Permissions.Parties.Parties.View"] });
    await expect.element(screen.getByRole("combobox", { name: "Customer" })).toBeVisible();
    expect(await accessibilityViolations()).toEqual([]);
  });
});
