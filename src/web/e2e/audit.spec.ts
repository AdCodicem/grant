import { expect, test } from "@playwright/test";

import { auditor, auditRecords, fakeAudit } from "./fake-audit.ts";
import { fakeHost, owner, reader, salesId } from "./fake-host.ts";

test("an auditor filters the trail, pages, reads a record, exports and checks the chain", async ({
  page,
}) => {
  const host = await fakeHost(page, auditor);
  await fakeAudit(page, host, auditor);
  await page.goto("/databases");

  await page
    .getByRole("navigation", { name: "Main" })
    .getByRole("link", { name: "Audit trail" })
    .click();
  await expect(
    page.getByRole("heading", { name: "Audit trail" }),
  ).toBeVisible();
  const table = page.getByRole("table", {
    name: "Audit records, newest first",
  });
  await expect(table.getByRole("row")).toHaveCount(51);
  await expect(
    page.getByText("50 records shown, older ones follow"),
  ).toBeVisible();

  await page.getByRole("button", { name: "Load more" }).click();
  await expect(
    page.getByText(`${String(auditRecords.length)} records shown`),
  ).toBeVisible();
  await expect(page.getByRole("button", { name: "Load more" })).toHaveCount(0);

  await page.getByRole("combobox", { name: "Category" }).click();
  await page.getByRole("option", { name: "Change" }).click();
  await expect(table.getByRole("row")).toHaveCount(6);
  await expect(page).toHaveURL(/category=change/);

  await page.getByRole("combobox", { name: "Actor" }).fill("alice");
  await page.getByRole("combobox", { name: "Actor" }).press("Enter");
  await expect(table.getByRole("row")).toHaveCount(4);

  const csv = page.getByRole("link", { name: "Export as CSV" });
  await expect(csv).toHaveAttribute(
    "href",
    "/api/audit/records/export?actor=alice&category=change&format=csv",
  );
  // The browser downloads the file itself, out of the page's routes: the link is what the
  // screen decides.
  await expect(csv).toHaveAttribute("download");

  await table.getByRole("link", { name: "Database edited" }).click();
  await expect(page.getByRole("heading", { name: "Record #3" })).toBeVisible();
  await expect(page.getByText("inventory.database.edited")).toBeVisible();
  await expect(
    page.getByText("old-sales.internal.example").first(),
  ).toBeVisible();
  await expect(page.getByRole("heading", { name: "Chain" })).toBeVisible();

  await page.getByRole("link", { name: "Audit trail" }).first().click();
  await page.getByRole("button", { name: "Check the integrity" }).click();
  await expect(page.getByText("The chain is intact")).toBeVisible();
});

test("an owner reads a database's history in its tab", async ({ page }) => {
  const host = await fakeHost(page, owner);
  await fakeAudit(page, host, owner);
  await page.goto(`/databases/${salesId}`);

  await page.getByRole("tab", { name: "History" }).click();

  const table = page.getByRole("table", {
    name: "History of Sales (production), newest first",
  });
  // Its registration, its edit, the request and its approval: never the billing database's.
  await expect(table.getByRole("row")).toHaveCount(5);
  await expect(table.getByText("Request approved")).toBeVisible();
  await expect(table.getByText("Billing (staging)")).toHaveCount(0);
  expect(
    host.requests.some(
      (request) =>
        request.path.startsWith("/api/audit/records?") &&
        request.path.includes(`database=${salesId}`),
    ),
  ).toBe(true);
});

test("a user reads their own activity, without the integrity check", async ({
  page,
}) => {
  const host = await fakeHost(page, reader);
  await fakeAudit(page, host, reader);
  await page.goto("/databases");

  await page.getByRole("link", { name: "My activity" }).click();

  await expect(
    page.getByRole("heading", { name: "My activity" }),
  ).toBeVisible();
  const table = page.getByRole("table", { name: "Your actions, newest first" });
  await expect(table.getByRole("row")).toHaveCount(3);
  await expect(table.getByText("Call refused")).toBeVisible();
  await expect(table.getByText("Request submitted")).toBeVisible();

  await page
    .getByRole("navigation", { name: "Main" })
    .getByRole("link", { name: "Audit trail" })
    .click();
  await expect(
    page.getByRole("heading", { name: "Audit trail" }),
  ).toBeVisible();
  await expect(page.getByRole("table")).toBeVisible();
  await expect(
    page.getByRole("button", { name: "Check the integrity" }),
  ).toHaveCount(0);
});
