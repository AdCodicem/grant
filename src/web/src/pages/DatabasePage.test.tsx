import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import { administrator, reader, renderApp, sales } from "../test/render";

const path = `/databases/${sales.id}`;

describe("DatabasePage", () => {
  it("shows the attributes and owners", async () => {
    renderApp(path, reader);

    expect(
      await screen.findByRole("heading", { name: "Sales (production)" }),
    ).toBeInTheDocument();
    expect(screen.getByText("sales-db.internal.example")).toBeInTheDocument();
    expect(screen.getByText("sales-production")).toBeInTheDocument();
    expect(screen.getByText("carol")).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Retire" }),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Check the connection" }),
    ).not.toBeInTheDocument();
  });

  it("checks the connection and shows the outcome, never more", async () => {
    const { requests } = renderApp(path, administrator, [
      ({ method, url }) =>
        method === "POST" && url.endsWith("/connection-check")
          ? {
              status: 200,
              body: {
                outcome: "authentication-failed",
                serverVersion: null,
                checkedAt: "2026-11-30T09:00:00Z",
              },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Check the connection" }),
    );

    expect(
      await screen.findByText("The server refused Grant's credential."),
    ).toBeInTheDocument();
    const check = requests.find((request) =>
      request.url.endsWith("/connection-check"),
    );
    expect(check?.headers["X-CSRF"]).toBe("1");
  });

  it("says when the secret does not name the database's server", async () => {
    renderApp(path, administrator, [
      ({ method, url }) =>
        method === "POST" && url.endsWith("/connection-check")
          ? {
              status: 200,
              body: {
                outcome: "secret-not-allowed",
                serverVersion: null,
                checkedAt: "2026-11-30T09:00:00Z",
              },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Check the connection" }),
    );

    expect(
      await screen.findByText(
        "The secret does not name this host and port among its servers: Grant did not use it.",
      ),
    ).toBeInTheDocument();
  });

  it("retires the database after a confirmation", async () => {
    const { requests } = renderApp(path, administrator, [
      ({ method, url }) =>
        method === "POST" && url.endsWith("/retire")
          ? { status: 204 }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Retire" }),
    );
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Retire" }),
    );

    await waitFor(() => {
      expect(
        requests.some(
          (request) =>
            request.method === "POST" && request.url.endsWith("/retire"),
        ),
      ).toBe(true);
    });
  });

  it("replaces the owners", async () => {
    const { requests } = renderApp(path, administrator, [
      ({ method, url }) =>
        method === "PUT" && url.endsWith("/owners")
          ? {
              status: 200,
              body: { users: ["carol", "dave"], groups: ["sales-dba"] },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Change owners" }),
    );
    await userEvent.type(
      screen.getByRole("combobox", { name: "Owner users" }),
      "dave{enter}",
    );
    await userEvent.click(screen.getByRole("button", { name: "Save owners" }));

    await waitFor(() => {
      const put = requests.find(
        (request) =>
          request.method === "PUT" && request.url.endsWith("/owners"),
      );
      expect(put?.body).toEqual({
        users: ["carol", "dave"],
        groups: ["sales-dba"],
      });
    });
  });

  it("shows the profiles the database offers", async () => {
    renderApp(path, reader);

    expect(
      await screen.findByText("Read every table and view."),
    ).toBeInTheDocument();
    expect(
      screen.getByText("Read, plus insert, update and delete rows."),
    ).toBeInTheDocument();
    expect(
      screen.queryByText("Write, plus create, alter and drop objects."),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Change profiles" }),
    ).not.toBeInTheDocument();
  });

  it("replaces the profiles, in their order", async () => {
    const { requests } = renderApp(path, administrator, [
      ({ method, url }) =>
        method === "PUT" && url.endsWith("/profiles")
          ? { status: 200, body: { profiles: ["read", "admin"] } }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Change profiles" }),
    );
    await userEvent.click(screen.getByRole("checkbox", { name: /^Write/ }));
    await userEvent.click(screen.getByRole("checkbox", { name: /^Admin/ }));
    await userEvent.click(
      screen.getByRole("button", { name: "Save profiles" }),
    );

    await waitFor(() => {
      const put = requests.find(
        (request) =>
          request.method === "PUT" && request.url.endsWith("/profiles"),
      );
      expect(put?.body).toEqual({ profiles: ["read", "admin"] });
      expect(put?.headers["X-CSRF"]).toBe("1");
    });
  });

  it("keeps at least one profile", async () => {
    renderApp(path, administrator);

    await userEvent.click(
      await screen.findByRole("button", { name: "Change profiles" }),
    );
    await userEvent.click(screen.getByRole("checkbox", { name: /^Read/ }));
    await userEvent.click(screen.getByRole("checkbox", { name: /^Write/ }));

    expect(screen.getByText("Offer at least one profile.")).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Save profiles" }),
    ).toBeDisabled();
  });

  it("tells a user a database they cannot see does not exist", async () => {
    renderApp(path, reader, [
      ({ url }) => (url.endsWith(sales.id) ? { status: 404 } : undefined),
    ]);

    expect(await screen.findByText("No such database")).toBeInTheDocument();
  });
});
