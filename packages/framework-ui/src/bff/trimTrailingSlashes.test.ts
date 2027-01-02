import { describe, expect, it } from "vitest";
import { trimTrailingSlashes } from "./trimTrailingSlashes";

describe("trimTrailingSlashes", () => {
  it.each([
    ["", ""],
    ["/", ""],
    ["/parties", "/parties"],
    ["/parties/", "/parties"],
    ["https://api.example.com///", "https://api.example.com"],
    ["//a//b", "//a//b"],
  ])("turns %j into %j", (value, expected) => {
    expect(trimTrailingSlashes(value)).toBe(expected);
  });
});
