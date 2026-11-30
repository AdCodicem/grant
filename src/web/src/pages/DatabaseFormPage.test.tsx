import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import { administrator, reader, renderApp, sales } from "../test/render";

async function choose(label: string, option: string) {
  await userEvent.click(screen.getByRole("combobox", { name: label }));
  await userEvent.click(await screen.findByRole("option", { name: option }));
}

describe("DatabaseFormPage", () => {
  it("registers a database with its owners", async () => {
    const { requests, router } = renderApp("/databases/new", administrator, [
      ({ method, url }) =>
        method === "POST" && url === "/api/inventory/databases"
          ? { status: 201, body: { id: sales.id } }
          : undefined,
    ]);

    await userEvent.type(
      await screen.findByRole("textbox", { name: "Name" }),
      "Sales (production)",
    );
    await choose("Engine", "SQL Server");
    await choose("Environment", "production");
    await choose("Hosting", "Azure");
    await userEvent.type(
      screen.getByRole("textbox", { name: "Host" }),
      "sales.database.windows.net",
    );
    await userEvent.type(
      screen.getByRole("textbox", { name: "Catalog" }),
      "sales",
    );
    await userEvent.type(
      screen.getByRole("combobox", { name: "Owner groups" }),
      "sales-dba{enter}",
    );
    await userEvent.click(screen.getByRole("button", { name: "Register" }));

    await waitFor(() => {
      expect(router.state.location.pathname).toBe(`/databases/${sales.id}`);
    });
    const post = requests.find((request) => request.method === "POST");
    expect(post?.body).toEqual({
      name: "Sales (production)",
      engine: "sqlserver",
      environment: "production",
      hosting: "azure",
      host: "sales.database.windows.net",
      port: 1433,
      catalog: "sales",
      connectionSecret: null,
      owners: { users: [], groups: ["sales-dba"] },
    });
    expect(post?.headers["X-CSRF"]).toBe("1");
  });

  it("shows the host's validation errors on the fields", async () => {
    renderApp("/databases/new", administrator, [
      ({ method }) =>
        method === "POST"
          ? {
              status: 400,
              body: {
                title: "Environment not defined",
                errors: {
                  environment: ["The environment 'qa' is not defined."],
                },
              },
            }
          : undefined,
    ]);

    await userEvent.type(
      await screen.findByRole("textbox", { name: "Name" }),
      "Sales",
    );
    await choose("Environment", "staging");
    await userEvent.type(
      screen.getByRole("textbox", { name: "Host" }),
      "sales-db",
    );
    await userEvent.type(
      screen.getByRole("textbox", { name: "Catalog" }),
      "sales",
    );
    await userEvent.click(screen.getByRole("button", { name: "Register" }));

    expect(
      await screen.findAllByText(/The environment 'qa' is not defined\./),
    ).not.toHaveLength(0);
  });

  it("edits every attribute but the engine", async () => {
    const { requests } = renderApp(
      `/databases/${sales.id}/edit`,
      administrator,
      [({ method }) => (method === "PUT" ? { status: 204 } : undefined)],
    );

    const name = await screen.findByRole("textbox", { name: "Name" });
    expect(screen.getByRole("combobox", { name: "Engine" })).toBeDisabled();
    await userEvent.clear(name);
    await userEvent.type(name, "Sales (EU)");
    await userEvent.clear(
      screen.getByRole("textbox", { name: "Connection secret" }),
    );
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    await waitFor(() => {
      const put = requests.find((request) => request.method === "PUT");
      expect(put?.body).toEqual({
        name: "Sales (EU)",
        environment: "production",
        hosting: "self-managed",
        host: "sales-db.internal.example",
        port: 5432,
        catalog: "sales",
        connectionSecret: null,
      });
    });
  });

  it("sends other users back to the list", async () => {
    const { router } = renderApp("/databases/new", reader);

    await waitFor(() => {
      expect(router.state.location.pathname).toBe("/databases");
    });
  });
});
