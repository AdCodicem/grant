import { MantineProvider } from "@mantine/core";
import { Notifications } from "@mantine/notifications";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router";
import { vi } from "vitest";

import type { DatabaseDetails, DatabaseSummary } from "../api/inventory";
import type { SessionUser } from "../api/session";
import { routes } from "../routes";

/** A request the app sent, as the fake host received it. */
export interface SentRequest {
  method: string;
  url: string;
  headers: Record<string, string>;
  body: unknown;
}

type Handler = (
  request: SentRequest,
) => { status: number; body?: unknown } | undefined;

export const administrator: SessionUser = {
  subject: "alice",
  name: "Alice Admin",
  roles: ["grant-inventory-admin"],
  groups: [],
};

export const reader: SessionUser = {
  subject: "bob",
  name: "Bob Reader",
  roles: [],
  groups: ["sales-dba"],
};

export const sales: DatabaseDetails = {
  id: "0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e8f",
  name: "Sales (production)",
  engine: "postgresql",
  environment: "production",
  environmentKind: "production",
  hosting: "self-managed",
  host: "sales-db.internal.example",
  port: 5432,
  catalog: "sales",
  connectionSecret: "sales-production",
  owners: { users: ["carol"], groups: ["sales-dba"] },
  profiles: ["read", "write"],
  retiredAt: null,
  createdBy: "alice",
  createdAt: "2026-11-30T09:00:00Z",
  modifiedBy: "alice",
  modifiedAt: "2026-11-30T09:00:00Z",
  version: "731",
};

export const hr: DatabaseSummary = {
  id: "0194f0c2-6b3a-7c1e-9a2f-3d4b5c6d7e90",
  name: "HR (staging)",
  engine: "sqlserver",
  environment: "staging",
  environmentKind: "non-production",
  hosting: "azure",
  owners: { users: [], groups: [] },
  profiles: ["read"],
  retiredAt: null,
  version: "732",
};

/**
 * Renders the app at <paramref name="path"/> against a fake host: <paramref name="handlers"/>
 * answer first, then the defaults (the session, the environments, the lists).
 */
export function renderApp(
  path: string,
  user: SessionUser | null,
  handlers: Handler[] = [],
) {
  const requests: SentRequest[] = [];
  const defaults: Handler = ({ method, url }) => {
    if (url === "/bff/user") {
      return user === null ? { status: 401 } : { status: 200, body: user };
    }
    if (method === "GET" && url === "/api/inventory/environments") {
      return {
        status: 200,
        body: [
          { name: "production", kind: "production", version: "701" },
          { name: "staging", kind: "non-production", version: "702" },
        ],
      };
    }
    if (method === "GET" && url.startsWith("/api/inventory/databases?")) {
      return { status: 200, body: [sales, hr] };
    }
    if (method === "GET" && url === `/api/inventory/databases/${sales.id}`) {
      return { status: 200, body: sales };
    }
    return undefined;
  };

  vi.stubGlobal(
    "fetch",
    vi.fn((input: string, init?: RequestInit) => {
      const request: SentRequest = {
        method: init?.method ?? "GET",
        url: input,
        headers: (init?.headers ?? {}) as Record<string, string>,
        body:
          typeof init?.body === "string" ? JSON.parse(init.body) : undefined,
      };
      requests.push(request);
      const answer = [...handlers, defaults]
        .map((handler) => handler(request))
        .find((result) => result !== undefined) ?? {
        status: 404,
      };
      const json =
        answer.body === undefined ? null : JSON.stringify(answer.body);
      return Promise.resolve(
        new Response(answer.status === 204 ? null : json, {
          status: answer.status,
          headers: {
            "Content-Type":
              answer.status >= 400
                ? "application/problem+json"
                : "application/json",
          },
        }),
      );
    }),
  );

  const router = createMemoryRouter(routes, { initialEntries: [path] });
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  render(
    <MantineProvider env="test">
      <Notifications />
      <QueryClientProvider client={queryClient}>
        <RouterProvider router={router} />
      </QueryClientProvider>
    </MantineProvider>,
  );
  return { requests, router };
}
