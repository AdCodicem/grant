import { expect, test, type Page } from "@playwright/test";

import {
  administrator,
  billingId,
  fakeHost,
  owner,
  reader,
  salesId,
} from "./fake-host.ts";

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
}) => {
  const host = await fakeHost(page, reader);
  await page.goto("/databases");

  await page.getByRole("link", { name: "Billing (staging)" }).click();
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
    page.getByRole("heading", { name: "Read access to Billing (staging)" }),
  ).toBeVisible();
  await expect(
    page.getByText("Approved by the policy", { exact: true }),
  ).toBeVisible();
  const submission = host.requests.find(
    (request) =>
      request.method === "POST" && request.path === "/api/access/requests",
  );
  expect(submission?.csrf).toBe("1");
  expect(submission?.body).toEqual({
    databaseId: billingId,
    profile: "read",
    duration: "04:00:00",
    reason: "Monthly report",
    start: null,
  });

  await page.getByRole("link", { name: "My access" }).click();
  const row = page.getByRole("row", { name: /Billing \(staging\)/ });
  await expect(row.getByText("Active")).toBeVisible();
  await expect(row.getByRole("button", { name: "Relinquish" })).toBeVisible();
});

test("an owner's request waits for another owner, where the policy would approve it alone", async ({
  page,
}) => {
  const host = await fakeHost(page, owner);
  const billing = host.databases.find((database) => database.id === billingId);
  if (billing !== undefined) {
    billing.owners = { users: ["carol"], groups: ["billing-dba"] };
  }
  await page.goto(`/databases/${billingId}`);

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
    page.getByRole("heading", { name: "Read access to Billing (staging)" }),
  ).toBeVisible();
  await expect(page.getByText("Pending").first()).toBeVisible();
  expect(host.accessRequests.at(0)?.policy.autoApproval).toBeNull();
});

test("an owner approves write access to production, and the grant shows", async ({
  page,
}) => {
  const host = await fakeHost(page, reader);
  await page.goto(`/databases/${salesId}`);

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
    page.getByRole("heading", { name: "Write access to Sales (production)" }),
  ).toBeVisible();
  await expect(page.getByText("Pending").first()).toBeVisible();
  // The requester owns the database through a group, yet never decides their own request.
  await expect(page.getByRole("button", { name: "Approve" })).toBeHidden();

  host.signInAs(owner);
  await page.goto("/databases");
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

  host.signInAs(reader);
  await page.goto("/access");
  const row = page.getByRole("row", { name: /Sales \(production\)/ });
  await expect(row.getByText("Active")).toBeVisible();
});

test("an owner refuses a request with a comment", async ({ page }) => {
  const host = await fakeHost(page, owner);
  const record = host.submit(reader, {
    databaseId: salesId,
    profile: "write",
    minutes: 240,
    reason: "Bulk fix",
  });
  await page.goto("/approvals");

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
  expect(
    host.requests.find((request) => request.path.endsWith("/refuse"))?.body,
  ).toEqual({ comment: "Read access is enough." });

  host.signInAs(reader);
  await page.goto(`/requests/${record.id}`);
  await expect(page.getByText("Refused").first()).toBeVisible();
  await expect(page.getByText("Read access is enough.")).toBeVisible();
});

test("a requester cancels a pending request", async ({ page }) => {
  const host = await fakeHost(page, reader);
  host.submit(reader, {
    databaseId: salesId,
    profile: "write",
    minutes: 60,
    reason: "Hotfix",
  });
  await page.goto("/access");

  const row = page.getByRole("row", { name: /Sales \(production\)/ });
  await row.getByRole("button", { name: "Cancel" }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Cancel the request" })
    .click();

  await expect(row.getByText("Cancelled")).toBeVisible();
  await expect(row.getByRole("button", { name: "Cancel" })).toBeHidden();
});

test("a requester relinquishes a grant", async ({ page }) => {
  const host = await fakeHost(page, reader);
  host.submit(reader, {
    databaseId: billingId,
    profile: "read",
    minutes: 120,
    reason: "Report",
  });
  await page.goto("/access");

  const row = page.getByRole("row", { name: /Billing \(staging\)/ });
  await expect(row.getByText("Active")).toBeVisible();
  await row.getByRole("button", { name: "Relinquish" }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Relinquish" })
    .click();

  await expect(row.getByText("Relinquished")).toBeVisible();
});

test("an owner revokes a grant from the database's page", async ({ page }) => {
  const host = await fakeHost(page, owner);
  const record = host.submit(reader, {
    databaseId: billingId,
    profile: "read",
    minutes: 120,
    reason: "Report",
  });
  await page.goto(`/databases/${billingId}`);

  await expect(
    page.getByRole("heading", { name: "Open grants" }),
  ).toBeVisible();
  const row = page.getByRole("row", { name: /Bob Reader/ });
  await row.getByRole("button", { name: "Revoke" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("textbox", { name: "Reason" }).fill("Report done");
  await dialog.getByRole("button", { name: "Revoke" }).click();

  await expect(page.getByText("No scheduled or active grant.")).toBeVisible();
  expect(record.closedAs).toBe("revoked");

  host.signInAs(reader);
  await page.goto(`/requests/${record.id}`);
  await expect(page.getByText("Revoked").first()).toBeVisible();
  await expect(page.getByText("Report done")).toBeVisible();
});

test("an owner gives a database its own policy, then removes it", async ({
  page,
}) => {
  const host = await fakeHost(page, owner);
  await page.goto(`/databases/${salesId}`);

  await expect(page.getByText("The production policy")).toBeVisible();
  await page.getByRole("button", { name: "Change the policy" }).click();
  await page.getByRole("radio", { name: "Two owners" }).check();
  await page.getByRole("textbox", { name: "Longest duration" }).fill("4");
  await page.getByRole("button", { name: "Save the policy" }).click();

  await expect(page.getByText("The policy was saved.")).toBeVisible();
  await expect(page.getByText("The database's own policy")).toBeVisible();
  await expect(page.getByText(/2 different owners approve/)).toBeVisible();
  await expect(page.getByText("4 hours", { exact: true })).toBeVisible();
  const put = host.requests.find(
    (request) =>
      request.method === "PUT" &&
      request.path === `/api/access/databases/${salesId}/policy`,
  );
  expect(put?.ifMatch).toBeNull();
  expect(put?.body).toEqual({
    approvals: 2,
    maxDuration: "04:00:00",
    autoApproval: null,
  });

  await page.getByRole("button", { name: "Remove its own policy" }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Remove" })
    .click();

  await expect(page.getByText("The production policy")).toBeVisible();
  const removal = host.requests.find((request) => request.method === "DELETE");
  expect(removal?.ifMatch).toMatch(/^"\d+"$/);
});

test("an administrator changes an environment kind's policy", async ({
  page,
}) => {
  const host = await fakeHost(page, administrator);
  await page.goto("/databases");

  await page.getByRole("link", { name: "Policies" }).click();
  await page
    .getByRole("button", { name: "Change the production policy" })
    .click();
  await page.getByRole("textbox", { name: "Longest duration" }).fill("12");
  await page
    .getByRole("combobox", { name: "Approved by the policy alone" })
    .click();
  await page.getByRole("option", { name: "Read", exact: true }).click();
  await page
    .getByRole("textbox", { name: "Longest duration approved alone" })
    .fill("2");
  await page
    .getByRole("combobox", { name: "Longest duration approved alone unit" })
    .selectOption("hours");
  await page.getByRole("button", { name: "Save the policy" }).click();

  await expect(
    page.getByText("The production policy was saved."),
  ).toBeVisible();
  await expect(page.getByText("Read, up to 2 hours")).toBeVisible();
  const first = host.requests.find((request) => request.method === "PUT");
  expect(first?.path).toBe("/api/access/policies/production");
  expect(first?.ifMatch).toBeNull();

  // A stored policy carries its version: the next change sends it back.
  await page
    .getByRole("button", { name: "Change the production policy" })
    .click();
  await page.getByRole("radio", { name: "Two owners" }).check();
  await page.getByRole("button", { name: "Save the policy" }).click();
  await expect(page.getByText(/2 different owners approve/)).toBeVisible();
  const second = host.requests
    .filter((request) => request.method === "PUT")
    .at(1);
  expect(second?.ifMatch).toMatch(/^"\d+"$/);
});

test("an administrator adds an owner by name", async ({ page }) => {
  const host = await fakeHost(page, administrator);
  await page.goto(`/databases/${salesId}`);

  await expect(page.getByText("Carol Owner")).toBeVisible();
  await page.getByRole("button", { name: "Change owners" }).click();
  await page.getByRole("combobox", { name: "Owner users" }).fill("Dave");
  await page.getByRole("option", { name: /Dave Developer/ }).click();
  await expect(page.getByText("Dave Developer (dave)")).toBeVisible();
  await page.getByRole("button", { name: "Save owners" }).click();

  await expect(page.getByText("The owners were saved.")).toBeVisible();
  await expect(page.getByText("Dave Developer")).toBeVisible();
  expect(
    host.requests.find((request) => request.path.endsWith("/owners"))?.body,
  ).toEqual({ users: ["carol", "dave"], groups: ["sales-dba"] });
});
