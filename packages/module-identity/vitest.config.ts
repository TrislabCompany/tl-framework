import tailwindcss from "@tailwindcss/vite";
import { playwright } from "@vitest/browser-playwright";
import { defineConfig } from "vitest/config";
import ports from "../../ports.json" with { type: "json" };

// Two projects: "unit" runs in Node (the API client, the route list, the package's boundary);
// "browser" renders the pages in a real Chromium through Playwright, with Tailwind building the
// classes of the kit and of the pages (src/testing/page.css), and checks behaviour and accessibility (axe).
// framework-ui comes from ../framework-ui (a file: link), whose own node_modules hold another copy of
// React and its friends; dedupe makes every import use this package's copy, as one app has one.
export default defineConfig({
  resolve: {
    dedupe: ["react", "react-dom", "react-router", "i18next", "react-i18next", "@tanstack/react-query"],
  },
  test: {
    projects: [
      {
        extends: true,
        test: {
          name: "unit",
          include: ["src/**/*.test.{ts,tsx}"],
          exclude: ["src/**/*.browser.test.tsx"],
          environment: "node",
        },
      },
      {
        extends: true,
        plugins: [tailwindcss()],
        test: {
          name: "browser",
          // The package's port (ports.json, docs/local-ports.md); a taken one is an error.
          api: { port: ports.ports.browser_tests_identity, strictPort: true },
          include: ["src/**/*.browser.test.tsx"],
          browser: {
            enabled: true,
            provider: playwright(),
            headless: true,
            instances: [{ browser: "chromium" as const }],
            viewport: { width: 1024, height: 768 },
          },
        },
      },
    ],
  },
});
