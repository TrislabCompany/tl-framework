import tailwindcss from "@tailwindcss/vite";
import { playwright } from "@vitest/browser-playwright";
import { defineConfig } from "vitest/config";
import ports from "../../ports.json" with { type: "json" };

// Three projects: "unit" runs in Node (the logic, the theme's contrast maths, the colour check);
// "browser" renders the components in a real Chromium through Playwright, with the theme's CSS
// loaded, and checks behaviour, accessibility (axe) and screenshots, light and dark; "kit" does the
// same for the UI kit with Tailwind building its classes (src/testing/kit.css), as in an app. Tailwind
// stays out of "browser", so the theme's screenshots keep the CSS exactly as written.
// Each browser project runs its own server, side by side, so each has its own port (ports.json,
// docs/local-ports.md); a taken port is an error, never another port.
// Each project gets its own browser settings: Vitest names the instances in place.
const browser = () => ({
  enabled: true,
  provider: playwright(),
  headless: true,
  instances: [{ browser: "chromium" as const }],
  viewport: { width: 640, height: 480 },
  expect: {
    toMatchScreenshot: {
      comparatorName: "pixelmatch" as const,
      // Anti-aliasing differs a little between machines; a real change moves far more.
      comparatorOptions: { allowedMismatchedPixelRatio: 0.01 },
    },
  },
});

const KIT = ["src/ui/**/*.browser.test.tsx", "src/list/**/*.browser.test.tsx"];

export default defineConfig({
  test: {
    projects: [
      {
        test: {
          name: "unit",
          include: ["src/**/*.test.{ts,tsx}"],
          exclude: ["src/**/*.browser.test.tsx"],
          environment: "node",
        },
      },
      {
        test: {
          name: "browser",
          api: { port: ports.ports.browser_tests, strictPort: true },
          include: ["src/**/*.browser.test.tsx"],
          exclude: KIT,
          browser: browser(),
        },
      },
      {
        plugins: [tailwindcss()],
        test: {
          name: "kit",
          api: { port: ports.ports.browser_tests_kit, strictPort: true },
          include: KIT,
          browser: browser(),
        },
      },
    ],
  },
});
