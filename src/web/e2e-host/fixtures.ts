import { randomUUID } from "node:crypto";

import type { Browser, Page } from "@playwright/test";

import { userCookie, type ProviderUser } from "./identity-provider.ts";
import { providerPort } from "./ports.ts";

// What the tests against the real host share: signing in through the fake provider, calling the
// host's API from a signed-in page, and the users and databases each test makes for itself. The
// tests run in parallel on one host and one database: every name a test makes carries its own
// suffix, so that no test sees another's users, owners, approvals or grants.

/** The users of one test: their subjects and groups carry the test's suffix. */
export interface People {
  administrator: ProviderUser;
  /** Requests access; in the group that owns Sales, as the fake host's reader is. */
  reader: ProviderUser;
  /** A named owner of both databases. */
  owner: ProviderUser;
  suffix: string;
}

export function people(): People {
  const suffix = randomUUID().slice(0, 8);
  const person = (
    subject: string,
    name: string,
    more: Partial<ProviderUser> = {},
  ): ProviderUser => ({
    subject: `${subject}-${suffix}`,
    name,
    email: `${subject}-${suffix}@example.com`,
    roles: [],
    groups: [],
    ...more,
  });
  return {
    administrator: person("alice", "Alice Admin", {
      roles: ["grant-inventory-admin"],
    }),
    reader: person("bob", "Bob Reader", { groups: [`sales-dba-${suffix}`] }),
    owner: person("carol", "Carol Owner"),
    suffix,
  };
}

/**
 * Signs `user` in through the fake provider (the host's /bff/login, the provider's authorize
 * endpoint, the host's callback), then lands on `path`. Signs out whoever was signed in.
 */
export async function signIn(page: Page, user: ProviderUser, path = "/") {
  const context = page.context();
  await context.clearCookies();
  await context.addCookies([
    {
      name: userCookie,
      value: Buffer.from(JSON.stringify(user)).toString("base64url"),
      url: `http://localhost:${String(providerPort)}`,
    },
  ]);
  await page.goto(
    `/bff/login?${new URLSearchParams({ returnUrl: path }).toString()}`,
  );
  await page.waitForURL((url) => url.pathname === path);
}

/** An answer of the host's API, as the page's fetch received it. */
export interface Answer {
  status: number;
  etag: string | null;
  body: unknown;
}

/** Calls the host's API from `page`, with its session cookie and the CSRF header. */
export async function call(
  page: Page,
  method: string,
  path: string,
  body?: unknown,
): Promise<Answer> {
  return page.evaluate(
    async ({ method, path, body }) => {
      const response = await fetch(path, {
        method,
        headers: { "Content-Type": "application/json", "X-CSRF": "1" },
        ...(body === undefined ? {} : { body: JSON.stringify(body) }),
      });
      const text = await response.text();
      return {
        status: response.status,
        etag: response.headers.get("ETag"),
        body: text === "" ? null : (JSON.parse(text) as unknown),
      };
    },
    { method, path, body },
  );
}

async function ok(page: Page, method: string, path: string, body?: unknown) {
  const answer = await call(page, method, path, body);
  if (answer.status >= 300) {
    throw new Error(
      `${method} ${path} answered ${String(answer.status)}: ${JSON.stringify(answer.body)}`,
    );
  }
  return answer;
}

/** The databases of one test, as the fake host's sample ones, in an environment of its own. */
export interface Inventory {
  salesId: string;
  billingId: string;
  /** "Sales (production)", "Billing (staging)", with the test's suffix. */
  salesName: string;
  billingName: string;
}

/**
 * Defines the test's environments (one of each kind) and registers its databases there as its
 * administrator: Sales in production (read and write, owned by the owner and the reader's group),
 * Billing outside production (read and write, owned by the owner and a group nobody is in).
 */
export async function inventory(
  browser: Browser,
  who: People,
): Promise<Inventory> {
  const context = await browser.newContext();
  const page = await context.newPage();
  try {
    await signIn(page, who.administrator);
    const production = `production-${who.suffix}`;
    const staging = `staging-${who.suffix}`;
    await ok(page, "PUT", `/api/inventory/environments/${production}`, {
      kind: "production",
    });
    await ok(page, "PUT", `/api/inventory/environments/${staging}`, {
      kind: "non-production",
    });
    const register = async (database: Record<string, unknown>) => {
      const answer = await ok(page, "POST", "/api/inventory/databases", {
        engine: "postgresql",
        hosting: "self-managed",
        port: 5432,
        ...database,
      });
      return (answer.body as { id: string }).id;
    };
    const salesName = `Sales (production) ${who.suffix}`;
    const billingName = `Billing (staging) ${who.suffix}`;
    const salesId = await register({
      name: salesName,
      environment: production,
      host: `sales-db-${who.suffix}.internal.example`,
      catalog: "sales",
      connectionSecret: "sales-production",
      owners: { users: [who.owner.subject], groups: who.reader.groups },
      profiles: ["read", "write"],
    });
    const billingId = await register({
      name: billingName,
      environment: staging,
      host: `billing-db-${who.suffix}.staging.example`,
      catalog: "billing",
      connectionSecret: "billing-staging",
      owners: {
        users: [who.owner.subject],
        groups: [`billing-dba-${who.suffix}`],
      },
      profiles: ["read", "write"],
    });
    return { salesId, billingId, salesName, billingName };
  } finally {
    await context.close();
  }
}

/** Submits a request from `page`, signed in as the requester, as the SPA would; returns its id. */
export async function submit(
  page: Page,
  request: {
    databaseId: string;
    profile: string;
    duration: string;
    reason: string;
  },
): Promise<string> {
  const answer = await ok(page, "POST", "/api/access/requests", {
    ...request,
    start: null,
  });
  return (answer.body as { id: string }).id;
}
