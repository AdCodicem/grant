import { expect, test, type Page } from "@playwright/test";

import { administrator, fakeHost, reader } from "./fake-host.ts";

async function choose(page: Page, label: string, option: string) {
  await page.getByRole("combobox", { name: label }).click();
  await page.getByRole("option", { name: option, exact: true }).click();
}

test("an administrator registers, checks, edits and retires a database", async ({
  page,
}) => {
  const host = await fakeHost(page, administrator);
  await page.goto("/databases");

  await page.getByRole("link", { name: "Register a database" }).click();
  // The selects first: a name typed just before choosing one was sometimes
  // lost, and the registration then failed validation.
  await choose(page, "Engine", "SQL Server");
  await choose(page, "Environment", "staging");
  await choose(page, "Hosting", "Azure");
  await page.getByRole("textbox", { name: "Name" }).fill("HR (staging)");
  await page
    .getByRole("textbox", { name: "Host" })
    .fill("hr.database.windows.net");
  await page.getByRole("textbox", { name: "Catalog" }).fill("hr");
  await page
    .getByRole("textbox", { name: "Connection secret" })
    .fill("hr-staging");
  await page.getByRole("combobox", { name: "Owner groups" }).fill("hr-dba");
  await page.getByRole("combobox", { name: "Owner groups" }).press("Enter");
  await page.getByRole("checkbox", { name: /^Write/ }).check();
  await page.getByRole("button", { name: "Register" }).click();

  await expect(
    page.getByRole("heading", { name: "HR (staging)" }),
  ).toBeVisible();
  await expect(page.getByText("hr-staging")).toBeVisible();
  const registration = host.requests.find(
    (request) =>
      request.method === "POST" && request.path === "/api/inventory/databases",
  );
  expect(registration?.csrf).toBe("1");
  expect(registration?.body).toMatchObject({
    engine: "sqlserver",
    port: 1433,
    owners: { users: [], groups: ["hr-dba"] },
    profiles: ["read", "write"],
  });

  await page.getByRole("button", { name: "Change profiles" }).click();
  await page.getByRole("checkbox", { name: /^Read/ }).uncheck();
  await page.getByRole("checkbox", { name: /^Admin/ }).check();
  await page.getByRole("button", { name: "Save profiles" }).click();
  await expect(page.getByText("The profiles were saved.")).toBeVisible();
  expect(
    host.requests.find((request) => request.path.endsWith("/profiles"))?.body,
  ).toEqual({ profiles: ["write", "admin"] });

  await page.getByRole("button", { name: "Check the connection" }).click();
  await expect(
    page.getByText(
      "Grant reached the server, signed in and found a supported engine.",
    ),
  ).toBeVisible();
  await expect(page.getByText("Server version: 18.1")).toBeVisible();

  await page.getByRole("link", { name: "Edit" }).click();
  await page.getByRole("textbox", { name: "Name" }).fill("HR (EU staging)");
  await page.getByRole("button", { name: "Save" }).click();
  await expect(
    page.getByRole("heading", { name: "HR (EU staging)" }),
  ).toBeVisible();

  await page.getByRole("button", { name: "Retire" }).click();
  await page
    .getByRole("dialog")
    .getByRole("button", { name: "Retire" })
    .click();
  await expect(page.getByText(/Retired on/)).toBeVisible();
  await expect(page.getByRole("button", { name: "Edit" })).toBeHidden();

  await page.getByRole("link", { name: "Databases" }).click();
  await expect(
    page.getByRole("link", { name: "HR (EU staging)" }),
  ).toBeHidden();
  // The segmented control hides its radios behind their labels.
  await page.locator("label[for$='-retired']").click();
  await expect(
    page.getByRole("link", { name: "HR (EU staging)" }),
  ).toBeVisible();
});

test("an administrator whose edit raced another reloads the latest version, then saves", async ({
  page,
}) => {
  const host = await fakeHost(page, administrator);
  const sales = host.databases[0];
  await page.goto(`/databases/${sales.id}/edit`);
  await page.getByRole("textbox", { name: "Name" }).fill("Sales (EU)");

  // Another administrator saves first, from the same version.
  Object.assign(sales, { catalog: "sales_eu", version: host.nextVersion() });
  await page.getByRole("button", { name: "Save" }).click();

  await expect(
    page.getByText("Someone else changed this database"),
  ).toBeVisible();
  await expect(page.getByRole("textbox", { name: "Name" })).toHaveValue(
    "Sales (EU)",
  );
  expect(sales.name).toBe("Sales (production)");

  await page.getByRole("button", { name: "Reload the latest version" }).click();
  await expect(page.getByRole("textbox", { name: "Catalog" })).toHaveValue(
    "sales_eu",
  );
  await expect(
    page.getByText("Someone else changed this database"),
  ).toBeHidden();
  await page.getByRole("textbox", { name: "Name" }).fill("Sales (EU)");
  await page.getByRole("button", { name: "Save" }).click();

  await expect(page.getByRole("heading", { name: "Sales (EU)" })).toBeVisible();
  expect(
    host.requests
      .filter((request) => request.method === "PUT")
      .map((request) => request.ifMatch),
  ).toEqual(['"731"', '"734"']);
  expect(sales).toMatchObject({ name: "Sales (EU)", catalog: "sales_eu" });
});

test("a user sees the databases they could request, without the administrator's actions", async ({
  page,
}) => {
  await fakeHost(page, reader);
  await page.goto("/databases");

  await expect(
    page.getByRole("link", { name: "Sales (production)" }),
  ).toBeVisible();
  await expect(
    page.getByRole("link", { name: "Register a database" }),
  ).toBeHidden();

  await page.getByRole("link", { name: "Sales (production)" }).click();
  await expect(
    page.getByRole("heading", { name: "Sales (production)" }),
  ).toBeVisible();
  await expect(
    page.getByRole("button", { name: "Check the connection" }),
  ).toBeHidden();
  await expect(
    page.getByRole("button", { name: "Change owners" }),
  ).toBeHidden();
  await expect(
    page.getByRole("button", { name: "Change profiles" }),
  ).toBeHidden();

  await page.goto("/databases/new");
  await expect(page).toHaveURL(/\/databases$/);
});

test("an administrator defines an environment", async ({ page }) => {
  const host = await fakeHost(page, administrator);
  await page.goto("/environments");

  await page.getByRole("textbox", { name: "Slug" }).fill("qa");
  await page.getByRole("button", { name: "Define or reclassify" }).click();

  await expect
    .poll(() =>
      host.requests.find(
        (request) =>
          request.method === "PUT" &&
          request.path === "/api/inventory/environments/qa",
      ),
    )
    .toMatchObject({ csrf: "1", ifMatch: null });
  await expect(
    page.getByRole("cell", { name: "qa", exact: true }),
  ).toBeVisible();

  await page.getByRole("textbox", { name: "Slug" }).fill("staging");
  await choose(page, "Kind", "Production");
  await page.getByRole("button", { name: "Define or reclassify" }).click();

  await expect
    .poll(() => host.environments.find((item) => item.name === "staging"))
    .toMatchObject({ kind: "production" });
  expect(
    host.requests.find(
      (request) => request.path === "/api/inventory/environments/staging",
    )?.ifMatch,
  ).toBe('"733"');
});
