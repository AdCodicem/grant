import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import { administrator, reader, renderApp } from "../test/render";

describe("EnvironmentsPage", () => {
  it("lists the environments and their kind", async () => {
    renderApp("/environments", reader);

    expect(await screen.findByText("staging")).toBeInTheDocument();
    expect(screen.getByText("Non-production")).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Define or reclassify" }),
    ).not.toBeInTheDocument();
  });

  it("lets an administrator define an environment", async () => {
    const { requests } = renderApp("/environments", administrator, [
      ({ method }) =>
        method === "PUT"
          ? {
              status: 201,
              body: { name: "staging-eu", kind: "non-production" },
            }
          : undefined,
    ]);

    await userEvent.type(
      await screen.findByRole("textbox", { name: "Slug" }),
      "staging-eu",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Define or reclassify" }),
    );

    await waitFor(() => {
      const put = requests.find((request) => request.method === "PUT");
      expect(put?.url).toBe("/api/inventory/environments/staging-eu");
      expect(put?.body).toEqual({ kind: "non-production" });
    });
  });
});
