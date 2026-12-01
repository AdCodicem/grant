import { expect, test } from "@playwright/test";

import { fakeHost } from "./fake-host.ts";

test("the home page offers to sign in", async ({ page }) => {
  await fakeHost(page, null);

  await page.goto("/");

  await expect(page.getByRole("heading", { name: "Grant" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Sign in" })).toHaveAttribute(
    "href",
    /^\/bff\/login\?returnUrl=/,
  );
});
