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
      expect(put?.headers["If-Match"]).toBeUndefined();
    });
  });

  it("sends the version it read when an administrator reclassifies an environment", async () => {
    const { requests } = renderApp("/environments", administrator, [
      ({ method }) =>
        method === "PUT"
          ? {
              status: 200,
              body: { name: "staging", kind: "production", version: "710" },
            }
          : undefined,
    ]);
    await screen.findByText("staging");

    await userEvent.type(
      screen.getByRole("textbox", { name: "Slug" }),
      "Staging",
    );
    await userEvent.click(screen.getByRole("combobox", { name: "Kind" }));
    await userEvent.click(
      await screen.findByRole("option", { name: "Production" }),
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Define or reclassify" }),
    );

    await waitFor(() => {
      const put = requests.find((request) => request.method === "PUT");
      expect(put?.body).toEqual({ kind: "production" });
      expect(put?.headers["If-Match"]).toBe('"702"');
    });
  });

  it("offers to reload the environments when someone else defined one meanwhile", async () => {
    // Another administrator defines qa once the page has read the environments.
    let environments = [
      { name: "production", kind: "production", version: "701" },
      { name: "staging", kind: "non-production", version: "702" },
    ];
    const { requests } = renderApp("/environments", administrator, [
      ({ method, url }) =>
        method === "GET" && url === "/api/inventory/environments"
          ? { status: 200, body: environments }
          : undefined,
      ({ method, headers }) => {
        if (method !== "PUT") {
          return undefined;
        }
        return headers["If-Match"] === '"703"'
          ? {
              status: 200,
              body: { name: "qa", kind: "non-production", version: "704" },
            }
          : { status: 428, body: { title: "Version required" } };
      },
    ]);
    const slug = await screen.findByRole("textbox", { name: "Slug" });
    await screen.findByText("staging");
    environments = [
      ...environments,
      { name: "qa", kind: "production", version: "703" },
    ];

    await userEvent.type(slug, "qa");
    await userEvent.click(
      screen.getByRole("button", { name: "Define or reclassify" }),
    );

    expect(
      await screen.findByText("Someone else changed this environment"),
    ).toBeInTheDocument();
    expect(slug).toHaveValue("qa");

    await userEvent.click(
      screen.getByRole("button", { name: "Reload the environments" }),
    );
    expect(await screen.findByRole("cell", { name: "qa" })).toBeInTheDocument();
    expect(
      screen.queryByText("Someone else changed this environment"),
    ).not.toBeInTheDocument();
    await userEvent.click(
      screen.getByRole("button", { name: "Define or reclassify" }),
    );

    await waitFor(() => {
      expect(
        requests
          .filter((request) => request.method === "PUT")
          .map((request) => request.headers["If-Match"]),
      ).toEqual([undefined, '"703"']);
    });
  });
});
