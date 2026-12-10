import { expect, test as base, type Page } from "@playwright/test";

import {
  call,
  inventory,
  people,
  signIn,
  submit,
  type Inventory,
  type People,
} from "./fixtures.ts";

// The access journeys of e2e/access.spec.ts (request, approve, refuse, cancel, relinquish,
// revoke), against the real host instead of the fake one: what the fake host answers there, the
// host answers here, from PostgreSQL, through a real session.

const escape = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

// Each test gets its own users and databases.
const test = base.extend<{ who: People; databases: Inventory }>({
  // eslint-disable-next-line no-empty-pattern -- Playwright reads the fixtures a fixture needs from this pattern.
  who: async ({}, provide) => {
    await provide(people());
  },
  databases: async ({ browser, who }, provide) => {
    await provide(await inventory(browser, who));
  },
});

async function requestAccess(
  page: Page,
  request: { profile: RegExp; hours: string; reason: string },
) {
  await page.getByRole("button", { name: "Request access" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("radio", { name: request.profile }).check();
  await dialog.getByRole("textbox", { name: "Duration" }).fill(request.hours);
  await dialog.getByRole("textbox", { name: "Reason" }).fill(request.reason);
  return dialog;
}

test("a user gets read access outside production at once, by its policy", async ({
  page,
  who,
  databases,
}) => {
  await signIn(page, who.reader, "/databases");

  await page.getByRole("link", { name: databases.billingName }).click();
  const dialog = await requestAccess(page, {
    profile: /^Read/,
    hours: "4",
    reason: "Monthly report",
  });
  await expect(
    dialog.getByText("The non-production policy decides it"),
  ).toBeVisible();
  await expect(
    dialog.getByText("The policy approves this request at once."),
  ).toBeVisible();
  await dialog.getByRole("button", { name: "Submit the request" }).click();

  await expect(
    page.getByRole("heading", {
      name: `Read access to ${databases.billingName}`,
    }),
  ).toBeVisible();
  await expect(
    page.getByText("Approved by the policy", { exact: true }),
  ).toBeVisible();

  await page.getByRole("link", { name: "My access" }).click();
  const row = page.getByRole("row", {
    name: new RegExp(escape(databases.billingName)),
  });
  await expect(row.getByText("Active")).toBeVisible();
  await expect(row.getByRole("button", { name: "Relinquish" })).toBeVisible();
});

test("an owner's request waits for another owner, where the policy would approve it alone", async ({
  page,
  who,
  databases,
}) => {
  await signIn(page, who.owner, `/databases/${databases.billingId}`);

  const dialog = await requestAccess(page, {
    profile: /^Read/,
    hours: "4",
    reason: "Monthly report",
  });
  await expect(
    dialog.getByText("This request waits for an owner's approval."),
  ).toBeVisible();
  await expect(dialog.getByText(/You may change this policy/)).toBeVisible();
  await dialog.getByRole("button", { name: "Submit the request" }).click();

  await expect(
    page.getByRole("heading", {
      name: `Read access to ${databases.billingName}`,
    }),
  ).toBeVisible();
  await expect(page.getByText("Pending").first()).toBeVisible();
});

test("an owner approves write access to production, and the grant shows", async ({
  page,
  who,
  databases,
}) => {
  await signIn(page, who.reader, `/databases/${databases.salesId}`);

  const dialog = await requestAccess(page, {
    profile: /^Write/,
    hours: "4",
    reason: "INC-4211",
  });
  await expect(
    dialog.getByText("The production policy decides it"),
  ).toBeVisible();
  await expect(
    dialog.getByText("This request waits for an owner's approval."),
  ).toBeVisible();
  await dialog.getByRole("button", { name: "Submit the request" }).click();
  await expect(
    page.getByRole("heading", {
      name: `Write access to ${databases.salesName}`,
    }),
  ).toBeVisible();
  await expect(page.getByText("Pending").first()).toBeVisible();
  // The requester owns the database through a group, yet never decides their own request.
  await expect(page.getByRole("button", { name: "Approve" })).toBeHidden();

  await signIn(page, who.owner, "/databases");
  await expect(page.getByLabel("1 waiting")).toBeVisible();
  await page.getByRole("link", { name: /Approvals/ }).click();
  await expect(page.getByText("Bob Reader")).toBeVisible();
  await page.getByRole("link", { name: "Review" }).click();
  await page.getByRole("button", { name: "Approve" }).click();
  const approval = page.getByRole("dialog");
  await approval.getByRole("textbox", { name: "Comment" }).fill("Go ahead");
  await approval.getByRole("button", { name: "Approve" }).click();

  await expect(page.getByText("You approved the request.")).toBeVisible();
  await expect(page.getByRole("heading", { name: "Grant" })).toBeVisible();
  await expect(page.getByText("Go ahead")).toBeVisible();
  await expect(page.getByLabel(/waiting/)).toBeHidden();

  await signIn(page, who.reader, "/access");
  const row = page.getByRole("row", {
    name: new RegExp(escape(databases.salesName)),
  });
  await expect(row.getByText("Active")).toBeVisible();
});

test("an owner refuses a request with a comment", async ({
  page,
  who,
  databases,
}) => {
  await signIn(page, who.reader);
  const id = await submit(page, {
    databaseId: databases.salesId,
    profile: "write",
    duration: "04:00:00",
    reason: "Bulk fix",
  });
  await signIn(page, who.owner, "/approvals");

  await page.getByRole("link", { name: "Review" }).click();
  await page.getByRole("button", { name: "Refuse" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("button", { name: "Refuse" }).click();
  await expect(dialog.getByText("Give a comment.")).toBeVisible();
  await dialog
    .getByRole("textbox", { name: "Comment" })
    .fill("Read access is enough.");
  await dialog.getByRole("button", { name: "Refuse" }).click();

  await expect(page.getByText("You refused the request.")).toBeVisible();

  await signIn(page, who.reader, `/requests/${id}`);
  await expect(page.getByText("Refused").first()).toBeVisible();
  await expect(page.getByText("Read access is enough.")).toBeVisible();
});

test("a requester cancels a pending request", async ({
  page,
  who,
  databases,
}) => {
  await signIn(page, who.reader);
  await submit(page, {
    databaseId: databases.salesId,
    profile: "write",
    duration: "01:00:00",
    reason: "Hotfix",
  });
  await page.goto("/access");

  const row = page.getByRole("row", {
    name: new RegExp(escape(databases.salesName)),
  });
  await row.getByRole("button", { name: "Cancel" }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Cancel the request" })
    .click();

  await expect(row.getByText("Cancelled")).toBeVisible();
  await expect(row.getByRole("button", { name: "Cancel" })).toBeHidden();
});

test("a requester relinquishes a grant", async ({ page, who, databases }) => {
  await signIn(page, who.reader);
  await submit(page, {
    databaseId: databases.billingId,
    profile: "read",
    duration: "02:00:00",
    reason: "Report",
  });
  await page.goto("/access");

  const row = page.getByRole("row", {
    name: new RegExp(escape(databases.billingName)),
  });
  await expect(row.getByText("Active")).toBeVisible();
  await row.getByRole("button", { name: "Relinquish" }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Relinquish" })
    .click();

  await expect(row.getByText("Relinquished")).toBeVisible();
});

test("an owner revokes a grant from the database's page", async ({
  page,
  who,
  databases,
}) => {
  await signIn(page, who.reader);
  const id = await submit(page, {
    databaseId: databases.billingId,
    profile: "read",
    duration: "02:00:00",
    reason: "Report",
  });
  await signIn(page, who.owner, `/databases/${databases.billingId}`);

  await expect(
    page.getByRole("heading", { name: "Open grants" }),
  ).toBeVisible();
  const row = page.getByRole("row", { name: /Bob Reader/ });
  await row.getByRole("button", { name: "Revoke" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("textbox", { name: "Reason" }).fill("Report done");
  await dialog.getByRole("button", { name: "Revoke" }).click();

  await expect(page.getByText("No scheduled or active grant.")).toBeVisible();
  const revoked = await call(page, "GET", `/api/access/requests/${id}`);
  expect(revoked.body).toMatchObject({ grant: { state: "revoked" } });

  await signIn(page, who.reader, `/requests/${id}`);
  await expect(page.getByText("Revoked").first()).toBeVisible();
  await expect(page.getByText("Report done")).toBeVisible();
});
