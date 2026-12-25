import { defineConfig } from "vitest/config";

// Everything runs in Node; the files that need a page say `@vitest-environment jsdom`, so no browser and no port.
// framework-ui comes from ../framework-ui (a file: link), whose own node_modules hold another copy of React and its
// friends; dedupe makes every import use this package's copy, as one app has one.
export default defineConfig({
  resolve: {
    dedupe: ["react", "react-dom", "react-router", "i18next", "react-i18next"],
  },
  test: {
    include: ["src/**/*.test.{ts,tsx}"],
    // The framework UI's build has extensionless relative imports, which Node cannot load as it is; Vite resolves them.
    server: { deps: { inline: [/framework-ui/] } },
  },
});
