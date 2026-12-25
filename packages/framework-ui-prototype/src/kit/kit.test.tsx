// @vitest-environment jsdom
import { act, cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import type { ReactNode } from "react";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { PrototypeKit, type PrototypeKitProps } from "./context.js";
import { ChipPicker, FormPage, SelectField, TextField } from "./form.js";
import { DataList, DataRow, ListToolbar } from "./list.js";

const i18n = vi.hoisted(() => ({ resolvedLanguage: "en-US" }));
vi.mock("react-i18next", () => ({ useTranslation: () => ({ i18n }) }));

const show = (node: ReactNode, kit: Omit<PrototypeKitProps, "children"> = {}) =>
  render(
    <MemoryRouter>
      <PrototypeKit {...kit}>{node}</PrototypeKit>
    </MemoryRouter>,
  );

afterEach(() => {
  cleanup();
  i18n.resolvedLanguage = "en-US";
});

describe("the form kit", () => {
  const form = (onSubmit: () => boolean) => (
    <FormPage title="New" backTo="/items" backLabel="Items" submitLabel="Save" onSubmit={onSubmit}>
      <TextField label="Name" value="" onChange={() => {}} error="Needed" />
    </FormPage>
  );

  it("takes the person to the first mistake when saving fails", async () => {
    const onSubmit = vi.fn(() => false);
    show(form(onSubmit));
    fireEvent.click(screen.getByRole("button", { name: "Save" }));
    await waitFor(() => expect(document.activeElement).toBe(screen.getByRole("textbox")));
    expect(onSubmit).toHaveBeenCalledTimes(1);
    expect(screen.getByRole("textbox").getAttribute("aria-describedby")).toContain("-error");
    expect(screen.getByRole("link", { name: "Cancel" }).getAttribute("href")).toBe("/items");
  });

  it("says in words that a field is optional, except where there is always an answer", () => {
    show(
      <>
        <TextField label="Note" value="" onChange={() => {}} />
        <TextField label="Day" type="date" value="2026-01-02" onChange={() => {}} />
        <SelectField label="Kind" value="a" onChange={() => {}} options={[{ id: "a", label: "A" }]} />
      </>,
    );
    expect(screen.getByLabelText("Note (optional)")).toBeTruthy();
    expect(screen.getByLabelText("Day")).toBeTruthy();
    expect(screen.getByLabelText("Kind")).toBeTruthy();
  });

  it("speaks the language on screen, and any a product adds", () => {
    i18n.resolvedLanguage = "sl-SI";
    show(form(() => true));
    expect(screen.getByRole("link", { name: "Prekliči" })).toBeTruthy();
    cleanup();
    i18n.resolvedLanguage = "de-DE";
    show(form(() => true), { texts: { "de-DE": { cancel: "Abbrechen" } } });
    expect(screen.getByRole("link", { name: "Abbrechen" })).toBeTruthy();
    // What the product has not translated is English.
    expect(screen.queryByText("(optional)", { exact: false })).toBeTruthy();
  });

  it("chooses several chips", () => {
    const onChange = vi.fn();
    show(<ChipPicker label="Who" options={[{ id: "a", label: "Ana" }, { id: "b", label: "Bor" }]} value={["a"]} onChange={onChange} />);
    expect(screen.getByRole("button", { name: "Ana" }).getAttribute("aria-pressed")).toBe("true");
    fireEvent.click(screen.getByRole("button", { name: "Bor" }));
    expect(onChange).toHaveBeenLastCalledWith(["a", "b"]);
    fireEvent.click(screen.getByRole("button", { name: "Ana" }));
    expect(onChange).toHaveBeenLastCalledWith([]);
  });
});

describe("the list kit", () => {
  const rows = (count: number) => (
    <DataList>
      {Array.from({ length: count }, (_, i) => (
        <DataRow key={i} title={`Row ${i + 1}`} />
      ))}
    </DataList>
  );

  it("shows a page at a time, of the size the product sets", () => {
    show(rows(5), { pageSizes: { desktop: 2, phone: 1 } });
    expect(screen.getAllByRole("listitem")).toHaveLength(2);
    expect(screen.getByText("1 to 2 of 5")).toBeTruthy();
    act(() => screen.getByRole("button", { name: "Next page" }).click());
    expect(screen.getByText("Row 3")).toBeTruthy();
    expect(screen.queryByText("Row 1")).toBeNull();
  });

  it("uses the phone's size on a narrow screen", () => {
    window.matchMedia = vi.fn(() => ({ matches: true, addEventListener() {}, removeEventListener() {} }) as unknown as MediaQueryList);
    show(rows(3), { pageSizes: { desktop: 2, phone: 1 } });
    expect(screen.getAllByRole("listitem")).toHaveLength(1);
    delete (window as { matchMedia?: unknown }).matchMedia;
  });

  it("goes back to the first page when the list changes, and stays there", () => {
    const kit = { pageSizes: { desktop: 2, phone: 2 } };
    const view = show(rows(5), kit);
    act(() => screen.getByRole("button", { name: "Next page" }).click());
    const again = (count: number) =>
      view.rerender(
        <MemoryRouter>
          <PrototypeKit {...kit}>{rows(count)}</PrototypeKit>
        </MemoryRouter>,
      );
    again(3);
    expect(screen.getByText("Row 1")).toBeTruthy();
    again(5);
    expect(screen.getByText("Row 1")).toBeTruthy();
  });

  it("links a row only to a page the person may open", () => {
    show(
      <ul>
        <DataRow to="/open" title="Open" />
        <DataRow to="/closed" title="Closed" />
      </ul>,
      { canOpen: (path) => path === "/open" },
    );
    expect(screen.getAllByRole("link")).toHaveLength(1);
    expect(screen.getByRole("link").getAttribute("href")).toBe("/open");
  });

  it("searches and filters", () => {
    const search = vi.fn();
    const filter = vi.fn();
    show(
      <ListToolbar
        search={{ value: "", onChange: search, label: "Search", placeholder: "Name" }}
        filter={{ value: "all", onChange: filter, label: "State", options: [{ id: "all", label: "All" }, { id: "done", label: "Done" }] }}
      />,
    );
    fireEvent.change(screen.getByRole("searchbox"), { target: { value: "a" } });
    fireEvent.click(screen.getByRole("button", { name: "Done" }));
    expect(search).toHaveBeenCalledWith("a");
    expect(filter).toHaveBeenCalledWith("done");
  });
});
