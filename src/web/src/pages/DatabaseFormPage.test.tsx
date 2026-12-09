import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import {
  administrator,
  reader,
  renderApp,
  sales,
  type SentRequest,
} from "../test/render";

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
    await userEvent.click(screen.getByRole("checkbox", { name: /^Admin/ }));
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
      profiles: ["read", "admin"],
    });
    expect(post?.headers["X-CSRF"]).toBe("1");
  });

  it("registers owner users found by name in the people directory", async () => {
    const { requests } = renderApp("/databases/new", administrator, [
      ({ method, url }) =>
        method === "POST" && url === "/api/inventory/databases"
          ? { status: 201, body: { id: sales.id } }
          : undefined,
    ]);

    await userEvent.type(
      await screen.findByRole("textbox", { name: "Name" }),
      "Sales (production)",
    );
    await choose("Engine", "PostgreSQL");
    await choose("Environment", "production");
    await choose("Hosting", "Self-managed");
    await userEvent.type(
      screen.getByRole("textbox", { name: "Host" }),
      "sales-db.internal.example",
    );
    await userEvent.type(
      screen.getByRole("textbox", { name: "Catalog" }),
      "sales",
    );
    await userEvent.type(
      screen.getByRole("combobox", { name: "Owner users" }),
      "Dave",
    );
    await userEvent.click(
      await screen.findByRole("option", { name: /Dave Developer/ }),
    );
    expect(
      await screen.findByText("Dave Developer (dave)"),
    ).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Register" }));

    await waitFor(() => {
      const post = requests.find((request) => request.method === "POST");
      expect(post?.body).toMatchObject({
        owners: { users: ["dave"], groups: [] },
      });
    });
  });

  it("refuses to register a database that offers no profile", async () => {
    const { requests } = renderApp("/databases/new", administrator);

    await userEvent.type(
      await screen.findByRole("textbox", { name: "Name" }),
      "Sales",
    );
    await choose("Environment", "production");
    await userEvent.type(screen.getByRole("textbox", { name: "Host" }), "db");
    await userEvent.type(
      screen.getByRole("textbox", { name: "Catalog" }),
      "sales",
    );
    await userEvent.click(screen.getByRole("checkbox", { name: /^Read/ }));
    await userEvent.click(screen.getByRole("button", { name: "Register" }));

    expect(
      await screen.findByText("Offer at least one profile."),
    ).toBeInTheDocument();
    expect(requests.some((request) => request.method === "POST")).toBe(false);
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

  it("shows a value the host refused on its field", async () => {
    renderApp("/databases/new", administrator, [
      ({ method }) =>
        method === "POST"
          ? {
              status: 400,
              body: {
                title: "One or more validation errors occurred.",
                errors: {
                  "$.host": ["The value is not a valid HostName."],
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
      "sales db",
    );
    await userEvent.type(
      screen.getByRole("textbox", { name: "Catalog" }),
      "sales",
    );
    await userEvent.click(screen.getByRole("button", { name: "Register" }));

    const host = screen.getByRole("textbox", { name: "Host" });
    await waitFor(() => {
      expect(host).toHaveAttribute("aria-invalid", "true");
    });
    expect(host).toHaveAccessibleDescription(
      /The value is not a valid HostName\./,
    );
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
      expect(put?.headers["If-Match"]).toBe('"731"');
    });
  });

  it("offers to reload when someone else changed the database, keeping the input until then", async () => {
    // The host as another administrator leaves it: renamed, at a newer version.
    let current = sales;
    const { requests, router } = renderApp(
      `/databases/${sales.id}/edit`,
      administrator,
      [
        ({ method, url }) =>
          method === "GET" && url === `/api/inventory/databases/${sales.id}`
            ? { status: 200, body: current }
            : undefined,
        ({ method, headers }: SentRequest) => {
          if (method !== "PUT") {
            return undefined;
          }
          return headers["If-Match"] === `"${current.version}"`
            ? { status: 200, body: { version: "741" } }
            : { status: 412, body: { title: "Version out of date" } };
        },
      ],
    );
    const name = await screen.findByRole("textbox", { name: "Name" });
    current = { ...sales, name: "Sales (theirs)", version: "740" };

    await userEvent.clear(name);
    await userEvent.type(name, "Sales (EU)");
    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    expect(
      await screen.findByText("Someone else changed this database"),
    ).toBeInTheDocument();
    expect(screen.getByText(/nothing was saved/)).toBeInTheDocument();
    expect(name).toHaveValue("Sales (EU)");
    expect(router.state.location.pathname).toBe(`/databases/${sales.id}/edit`);

    await userEvent.click(
      screen.getByRole("button", { name: "Reload the latest version" }),
    );

    await waitFor(() => {
      expect(screen.getByRole("textbox", { name: "Name" })).toHaveValue(
        "Sales (theirs)",
      );
    });
    expect(
      screen.queryByText("Someone else changed this database"),
    ).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Save" }));

    await waitFor(() => {
      expect(router.state.location.pathname).toBe(`/databases/${sales.id}`);
    });
    const puts = requests.filter((request) => request.method === "PUT");
    expect(puts.map((put) => put.headers["If-Match"])).toEqual([
      '"731"',
      '"740"',
    ]);
  });

  it("sends other users back to the list", async () => {
    const { router } = renderApp("/databases/new", reader);

    await waitFor(() => {
      expect(router.state.location.pathname).toBe("/databases");
    });
  });
});

describe("DatabaseFormPage edge paths", () => {
  it("refuses a port out of range and sends a named secret", async () => {
    const { requests } = renderApp("/databases/new", administrator, [
      ({ method }) =>
        method === "POST" ? { status: 201, body: { id: sales.id } } : undefined,
    ]);

    await userEvent.type(
      await screen.findByRole("textbox", { name: "Name" }),
      "Sales",
    );
    await choose("Environment", "production");
    await userEvent.type(screen.getByRole("textbox", { name: "Host" }), "db");
    await userEvent.type(
      screen.getByRole("textbox", { name: "Catalog" }),
      "sales",
    );
    await userEvent.type(
      screen.getByRole("textbox", { name: "Connection secret" }),
      " sales-production ",
    );
    const port = screen.getByRole("textbox", { name: "Port" });
    await userEvent.clear(port);
    await userEvent.click(screen.getByRole("button", { name: "Register" }));
    expect(
      await screen.findByText("A port is between 1 and 65535."),
    ).toBeInTheDocument();

    await userEvent.type(port, "5432");
    await userEvent.click(screen.getByRole("button", { name: "Register" }));

    await waitFor(() => {
      const post = requests.find((request) => request.method === "POST");
      expect(post?.body).toMatchObject({
        connectionSecret: "sales-production",
        port: 5432,
      });
    });
  });

  it("shows a failed edit, and a network failure", async () => {
    let calls = 0;
    renderApp(`/databases/${sales.id}/edit`, administrator, [
      ({ method }) => {
        if (method !== "PUT") {
          return undefined;
        }
        calls += 1;
        if (calls === 1) {
          return { status: 409, body: { title: "Database retired" } };
        }
        throw new TypeError("Failed to fetch");
      },
    ]);

    await userEvent.click(await screen.findByRole("button", { name: "Save" }));
    expect(
      await screen.findByText("The database was not saved"),
    ).toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Save" }));
    expect(await screen.findByText("Failed to fetch")).toBeInTheDocument();
  });
});
