import { describe, expect, it } from "vitest";
import { render } from "vitest-browser-react";
import { accessibilityViolations } from "../testing/browser";
import "../testing/kit.css";
import { Toaster, toast } from "./Toaster";

describe("Toaster", () => {
  it("shows a toast from anywhere in the app, announced politely", async () => {
    const screen = await render(<Toaster />);
    toast.success("Invitation sent");
    await expect.element(screen.getByText("Invitation sent")).toBeVisible();
    expect(document.querySelector('[aria-live="polite"]')).not.toBeNull();
    expect(await accessibilityViolations(document.body)).toEqual([]);
  });
});
