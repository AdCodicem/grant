/// <reference types="vitest/config" />
import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

// Under Aspire, the host's address comes from service discovery; alone, the host's
// default development port.
const hostUrl = process.env.services__host__http__0 ?? "http://localhost:5189";

// The host serves the API and the session (backend for frontend); Vite proxies to it
// without changing the Host header, so cookies and OIDC redirects use Vite's origin.
const proxied = ["/api", "/bff", "/signin-oidc", "/signout-callback-oidc"];

export default defineConfig({
  plugins: [react()],
  // A GitHub Pages project site is served under /<repository>/: the deployment
  // workflow sets VITE_BASE_PATH. Everything else serves the app at the root.
  base: process.env.VITE_BASE_PATH ?? "/",
  server: {
    port: Number(process.env.PORT ?? 5173),
    strictPort: true,
    proxy: Object.fromEntries(
      proxied.map((path) => [path, { target: hostUrl, changeOrigin: false }]),
    ),
  },
  test: {
    environment: "jsdom",
    setupFiles: ["./src/test/setup.ts"],
    // Form tests type field by field; under coverage instrumentation they outgrow 5 s.
    testTimeout: 15_000,
    include: ["src/**/*.test.{ts,tsx}"],
    coverage: {
      provider: "v8",
      include: ["src/**/*.{ts,tsx}"],
      // browser.ts only hands a URL to window.location, which jsdom cannot follow.
      exclude: [
        "src/**/*.test.{ts,tsx}",
        "src/test/**",
        "src/main.tsx",
        "src/browser.ts",
      ],
      // lcov for Codecov, json-summary for the CI job summary.
      reporter: ["text", "lcov", "json-summary"],
      reportsDirectory: "coverage",
    },
  },
});
