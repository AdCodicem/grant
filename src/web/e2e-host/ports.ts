// The ports of the end-to-end run against the real host, apart from the development ones
// (Vite 5173, the host 5189, Keycloak 8080) so that it runs beside the Aspire stack.

/** Where `vite preview` serves the production build and proxies to the host. */
export const previewPort = 4183;
/** Where Grant.Host listens. */
export const hostPort = 5291;
/** Where the fake OpenID Connect provider listens. */
export const providerPort = 5292;
