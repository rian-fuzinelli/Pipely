import { defineConfig } from "vitest/config";

// Unit tests live next to the code in src/; e2e/ belongs to Playwright.
export default defineConfig({
  // tsconfig keeps JSX as is for Next.js, so the tests have to compile it.
  oxc: { jsx: { runtime: "automatic" } },
  test: { include: ["src/**/*.test.ts"] },
});
