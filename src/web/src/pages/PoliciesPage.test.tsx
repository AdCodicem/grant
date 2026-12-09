import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import { administrator, kindPolicies, reader, renderApp } from "../test/render";

describe("PoliciesPage", () => {
  it("shows both kinds' policies to an administrator", async () => {
    renderApp("/policies", administrator);

    expect(
      await screen.findByRole("heading", { name: "Production policy" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("heading", { name: "Non-production policy" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Grant's default")).toBeInTheDocument();
    expect(screen.getByText("Read, up to 1 day")).toBeInTheDocument();
    expect(await screen.findByText(/^Changed .* by$/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Policies" })).toBeInTheDocument();
  });

  it("changes a kind's policy with its version", async () => {
    const { requests } = renderApp("/policies", administrator, [
      ({ method, url }) =>
        method === "PUT" && url === "/api/access/policies/production"
          ? {
              status: 200,
              body: { ...kindPolicies[0], maxDuration: "12:00:00" },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Change the production policy",
      }),
    );
    const longest = screen.getByRole("textbox", { name: "Longest duration" });
    await userEvent.clear(longest);
    await userEvent.type(longest, "12");
    await userEvent.click(
      screen.getByRole("button", { name: "Save the policy" }),
    );

    await waitFor(() => {
      const put = requests.find((request) => request.method === "PUT");
      expect(put?.body).toEqual({
        approvals: 1,
        maxDuration: "12:00:00",
        autoApproval: null,
      });
      expect(put?.headers["If-Match"]).toBe('"731"');
    });
    expect(
      await screen.findByText("The production policy was saved."),
    ).toBeInTheDocument();
  });

  it("stores a default policy without a version, and offers to reload a stale one", async () => {
    const { requests } = renderApp("/policies", administrator, [
      ({ method, url }) =>
        method === "PUT" && url === "/api/access/policies/non-production"
          ? { status: 428, body: { title: "Version required" } }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Change the non-production policy",
      }),
    );
    await userEvent.click(screen.getByRole("radio", { name: "Two owners" }));
    await userEvent.click(
      screen.getByRole("button", { name: "Save the policy" }),
    );

    expect(
      await screen.findByText("Someone else changed the non-production policy"),
    ).toBeInTheDocument();
    const put = requests.find((request) => request.method === "PUT");
    expect(put?.body).toEqual({
      approvals: 2,
      maxDuration: "7.00:00:00",
      autoApproval: { upTo: "read", maxDuration: "1.00:00:00" },
    });
    expect(put?.headers["If-Match"]).toBeUndefined();

    await userEvent.click(
      screen.getByRole("button", { name: "Reload the latest policy" }),
    );
    await waitFor(() => {
      expect(
        screen.queryByText("Someone else changed the non-production policy"),
      ).toBeNull();
    });
  });

  it("sends other users back to the databases", async () => {
    const { router } = renderApp("/policies", reader);

    await waitFor(() => {
      expect(router.state.location.pathname).toBe("/databases");
    });
    expect(
      screen.queryByRole("link", { name: "Policies" }),
    ).not.toBeInTheDocument();
  });

  it("says when the policies cannot be read", async () => {
    renderApp("/policies", administrator, [
      ({ url }) =>
        url === "/api/access/policies"
          ? { status: 500, body: { title: "Boom" } }
          : undefined,
    ]);

    expect(
      await screen.findByText("The policies could not be read"),
    ).toBeInTheDocument();
  });

  it("cancels an edit without saving it", async () => {
    const { requests } = renderApp("/policies", administrator);

    await userEvent.click(
      await screen.findByRole("button", {
        name: "Change the production policy",
      }),
    );
    await userEvent.click(screen.getByRole("radio", { name: "Two owners" }));
    await userEvent.click(screen.getByRole("button", { name: "Cancel" }));

    expect(
      screen.queryByRole("button", { name: "Save the policy" }),
    ).not.toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Change the production policy" }),
    ).toBeInTheDocument();
    expect(requests.some((request) => request.method === "PUT")).toBe(false);
  });
});
