import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";

import { administrator, renderApp } from "./test/render";

describe("App", () => {
  it("offers to sign in when nobody is signed in", async () => {
    renderApp("/databases?environment=staging", null);

    const signIn = await screen.findByRole("link", { name: "Sign in" });
    expect(signIn).toHaveAttribute(
      "href",
      "/bff/login?returnUrl=%2Fdatabases%3Fenvironment%3Dstaging",
    );
  });

  it("shows the signed-in user and the inventory", async () => {
    renderApp("/", administrator);

    expect(
      await screen.findByRole("heading", { name: "Databases" }),
    ).toBeInTheDocument();
    expect(screen.getByText(/Alice Admin/)).toBeInTheDocument();
  });
});
