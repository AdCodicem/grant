import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import type { DatabaseDetails } from "../api/inventory";
import { administrator, reader, renderApp, sales } from "../test/render";

const path = `/databases/${sales.id}`;

/**
 * A host that keeps the database's version: a change sent from another version than the current
 * one answers 412. Tests replace `host.current` to play another administrator's change.
 */
function versionedHost(method: string, action: string, answer: unknown) {
  const host: { current: DatabaseDetails } = { current: sales };
  const handlers: Parameters<typeof renderApp>[2] = [
    ({ method: sent, url }) =>
      sent === "GET" && url === `/api/inventory/databases/${sales.id}`
        ? { status: 200, body: host.current }
        : undefined,
    ({ method: sent, url, headers }) => {
      if (sent !== method || !url.endsWith(action)) {
        return undefined;
      }
      return headers["If-Match"] === `"${host.current.version}"`
        ? { status: 200, body: answer }
        : { status: 412, body: { title: "Version out of date" } };
    },
  ];
  return { host, handlers };
}

function sentIfMatch(
  requests: { method: string; url: string; headers: Record<string, string> }[],
  method: string,
  action: string,
) {
  return requests
    .filter(
      (request) => request.method === method && request.url.endsWith(action),
    )
    .map((request) => request.headers["If-Match"]);
}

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
    expect(sentIfMatch(requests, "POST", "/retire")).toEqual(['"731"']);
  });

  it("offers to reload before retiring when someone else changed the database", async () => {
    const { host, handlers } = versionedHost("POST", "/retire", {
      retiredAt: "2026-11-30T10:00:00Z",
      version: "741",
    });
    const { requests } = renderApp(path, administrator, handlers);

    await userEvent.click(
      await screen.findByRole("button", { name: "Retire" }),
    );
    host.current = { ...sales, name: "Sales (theirs)", version: "740" };
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Retire" }),
    );

    expect(
      await within(dialog).findByText("Someone else changed this database"),
    ).toBeInTheDocument();
    expect(within(dialog).getByText(/it was not retired/)).toBeInTheDocument();
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Reload the latest version" }),
    );
    expect(
      await screen.findByRole("heading", { name: "Sales (theirs)" }),
    ).toBeInTheDocument();
    await waitFor(() => {
      expect(
        within(dialog).queryByText("Someone else changed this database"),
      ).not.toBeInTheDocument();
    });
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Retire" }),
    );

    await waitFor(() => {
      expect(sentIfMatch(requests, "POST", "/retire")).toEqual([
        '"731"',
        '"740"',
      ]);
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
      expect(put?.headers["If-Match"]).toBe('"731"');
    });
  });

  it("offers to reload the owners when someone else changed them, keeping the list until then", async () => {
    const { host, handlers } = versionedHost("PUT", "/owners", {
      users: ["dave", "erin"],
      groups: [],
      version: "741",
    });
    const { requests } = renderApp(path, administrator, handlers);

    await userEvent.click(
      await screen.findByRole("button", { name: "Change owners" }),
    );
    host.current = {
      ...sales,
      owners: { users: ["erin"], groups: [] },
      version: "740",
    };
    await userEvent.type(
      screen.getByRole("combobox", { name: "Owner users" }),
      "dave{enter}",
    );
    await userEvent.click(screen.getByRole("button", { name: "Save owners" }));

    expect(
      await screen.findByText("Someone else changed this database"),
    ).toBeInTheDocument();
    // The owner pills name the people the directory knows.
    expect(
      await screen.findByText("Dave Developer (dave)"),
    ).toBeInTheDocument();
    expect(screen.getByText("Carol Owner (carol)")).toBeInTheDocument();

    await userEvent.click(
      screen.getByRole("button", { name: "Reload the latest owners" }),
    );

    expect(await screen.findByText("erin")).toBeInTheDocument();
    expect(screen.queryByText("Dave Developer (dave)")).not.toBeInTheDocument();
    expect(screen.queryByText("Carol Owner (carol)")).not.toBeInTheDocument();
    await userEvent.type(
      screen.getByRole("combobox", { name: "Owner users" }),
      "dave{enter}",
    );
    await userEvent.click(screen.getByRole("button", { name: "Save owners" }));

    await waitFor(() => {
      expect(sentIfMatch(requests, "PUT", "/owners")).toEqual([
        '"731"',
        '"740"',
      ]);
    });
    const puts = requests.filter((request) => request.url.endsWith("/owners"));
    expect(puts[1]?.body).toEqual({ users: ["erin", "dave"], groups: [] });
  });

  it("names the owners next to their subjects", async () => {
    renderApp(path, reader);

    expect(await screen.findByText("Carol Owner")).toBeInTheDocument();
    expect(screen.getByText("carol")).toBeInTheDocument();
  });

  it("adds an owner by name from the people directory", async () => {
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
    expect(await screen.findByText("Carol Owner (carol)")).toBeInTheDocument();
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
    const search = requests.find((request) =>
      request.url.startsWith("/api/identity/people?search="),
    );
    expect(search?.url).toBe("/api/identity/people?search=Dave");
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
      expect(put?.headers["If-Match"]).toBe('"731"');
    });
  });

  it("offers to reload the profiles when someone else changed them", async () => {
    const { host, handlers } = versionedHost("PUT", "/profiles", {
      profiles: ["read", "admin"],
      version: "741",
    });
    const { requests } = renderApp(path, administrator, handlers);

    await userEvent.click(
      await screen.findByRole("button", { name: "Change profiles" }),
    );
    host.current = { ...sales, profiles: ["read"], version: "740" };
    await userEvent.click(screen.getByRole("checkbox", { name: /^Admin/ }));
    await userEvent.click(
      screen.getByRole("button", { name: "Save profiles" }),
    );

    expect(
      await screen.findByText("Someone else changed this database"),
    ).toBeInTheDocument();
    expect(screen.getByRole("checkbox", { name: /^Admin/ })).toBeChecked();

    await userEvent.click(
      screen.getByRole("button", { name: "Reload the latest profiles" }),
    );

    await waitFor(() => {
      expect(
        screen.getByRole("checkbox", { name: /^Write/ }),
      ).not.toBeChecked();
    });
    expect(screen.getByRole("checkbox", { name: /^Admin/ })).not.toBeChecked();
    await userEvent.click(screen.getByRole("checkbox", { name: /^Admin/ }));
    await userEvent.click(
      screen.getByRole("button", { name: "Save profiles" }),
    );

    await waitFor(() => {
      expect(sentIfMatch(requests, "PUT", "/profiles")).toEqual([
        '"731"',
        '"740"',
      ]);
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

  it("names each owner user, separated by commas", async () => {
    renderApp(path, reader, [
      ({ method, url }) =>
        method === "GET" && url === `/api/inventory/databases/${sales.id}`
          ? {
              status: 200,
              body: {
                ...sales,
                owners: { users: ["carol", "erin"], groups: [] },
              },
            }
          : undefined,
    ]);

    const users = await screen.findByText("Users:");
    await waitFor(() => {
      // Erin never signed in: the directory knows no name for her.
      expect(users.parentElement?.textContent).toBe(
        "Users: Carol Owner carol, erin",
      );
    });
  });

  it("removes an owner with the pill's remove button", async () => {
    const { requests } = renderApp(path, administrator, [
      ({ method, url }) =>
        method === "PUT" && url.endsWith("/owners")
          ? {
              status: 200,
              body: { users: [], groups: ["sales-dba"], version: "741" },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Change owners" }),
    );
    const pill = await screen.findByText("Carol Owner (carol)");
    // Mantine hides the pill's remove button from assistive technologies: Backspace
    // removes a pill from the keyboard.
    await userEvent.click(
      within(pill.parentElement ?? pill).getByRole("button", { hidden: true }),
    );
    expect(screen.queryByText("Carol Owner (carol)")).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Save owners" }));

    await waitFor(() => {
      const put = requests.find(
        (request) =>
          request.method === "PUT" && request.url.endsWith("/owners"),
      );
      expect(put?.body).toEqual({ users: [], groups: ["sales-dba"] });
    });
  });

  it("offers a person the directory knows without a name by subject and email", async () => {
    const { requests } = renderApp(path, administrator, [
      ({ method, url }) =>
        method === "GET" && url === "/api/identity/people?search=frank"
          ? {
              status: 200,
              body: [
                { subject: "frank", name: null, email: "frank@example.com" },
              ],
            }
          : undefined,
      ({ method, url }) =>
        method === "PUT" && url.endsWith("/owners")
          ? {
              status: 200,
              body: {
                users: ["carol", "frank"],
                groups: ["sales-dba"],
                version: "741",
              },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Change owners" }),
    );
    await userEvent.type(
      screen.getByRole("combobox", { name: "Owner users" }),
      "frank",
    );
    const option = await screen.findByRole("option", {
      name: /frank@example\.com/,
    });
    expect(within(option).getByText("frank")).toBeInTheDocument();
    expect(
      within(option).getByText("frank@example.com · frank"),
    ).toBeInTheDocument();
    await userEvent.click(option);
    await userEvent.click(screen.getByRole("button", { name: "Save owners" }));

    await waitFor(() => {
      const put = requests.find(
        (request) =>
          request.method === "PUT" && request.url.endsWith("/owners"),
      );
      expect(put?.body).toEqual({
        users: ["carol", "frank"],
        groups: ["sales-dba"],
      });
    });
  });
});
