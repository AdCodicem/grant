import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import { administrator, renderApp, sales } from "../test/render";

const path = `/databases/${sales.id}`;
const failure = {
  status: 500,
  body: { title: "Boom", detail: "The host failed." },
};

describe("error and edge paths", () => {
  it("says when the databases cannot be listed", async () => {
    renderApp("/databases", administrator, [
      ({ url }) =>
        url.startsWith("/api/inventory/databases?") ? failure : undefined,
    ]);

    expect(
      await screen.findByText("The databases could not be listed"),
    ).toBeInTheDocument();
  });

  it("asks the host for one environment and one kind", async () => {
    const { requests } = renderApp("/databases", administrator);
    await screen.findByRole("link", { name: "Sales (production)" });

    await userEvent.click(
      screen.getByRole("combobox", { name: "Environment" }),
    );
    await userEvent.click(
      await screen.findByRole("option", { name: "staging" }),
    );
    await userEvent.click(screen.getByRole("combobox", { name: "Kind" }));
    await userEvent.click(
      await screen.findByRole("option", { name: "Non-production" }),
    );

    await waitFor(() => {
      expect(
        requests.some(
          (request) =>
            request.url.includes("environment=staging") &&
            request.url.includes("kind=non-production"),
        ),
      ).toBe(true);
    });
  });

  it("says when a database cannot be read", async () => {
    renderApp(path, administrator, [
      ({ url }) => (url.endsWith(sales.id) ? failure : undefined),
    ]);

    expect(
      await screen.findByText("The database could not be read"),
    ).toBeInTheDocument();
  });

  it("shows a retired database without the administrator's actions", async () => {
    renderApp(path, administrator, [
      ({ url }) =>
        url.endsWith(sales.id)
          ? {
              status: 200,
              body: { ...sales, retiredAt: "2026-11-30T10:00:00Z" },
            }
          : undefined,
    ]);

    expect(await screen.findByText(/Retired on/)).toBeInTheDocument();
    expect(
      screen.queryByRole("link", { name: "Edit" }),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Change owners" }),
    ).not.toBeInTheDocument();
  });

  it("keeps the retire dialog open with the error", async () => {
    renderApp(path, administrator, [
      ({ method, url }) =>
        method === "POST" && url.endsWith("/retire")
          ? { status: 409, body: { title: "Database retired" } }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Retire" }),
    );
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Retire" }),
    );

    expect(
      await within(dialog).findByText("Database retired"),
    ).toBeInTheDocument();
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Cancel" }),
    );
  });

  it("shows the server's version after a successful check, and a failed call", async () => {
    let calls = 0;
    renderApp(path, administrator, [
      ({ method, url }) => {
        if (method !== "POST" || !url.endsWith("/connection-check")) {
          return undefined;
        }
        calls += 1;
        return calls === 1
          ? {
              status: 200,
              body: {
                outcome: "succeeded",
                serverVersion: "18.1",
                checkedAt: "2026-11-30T09:00:00Z",
              },
            }
          : failure;
      },
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Check the connection" }),
    );
    expect(await screen.findByText("Server version: 18.1")).toBeInTheDocument();
    expect(screen.getByText("Connected")).toBeInTheDocument();

    await userEvent.click(
      screen.getByRole("button", { name: "Check the connection" }),
    );
    expect(await screen.findByText(/The host failed\./)).toBeInTheDocument();
  });

  it("cancels an owners change, and shows a refused one", async () => {
    renderApp(path, administrator, [
      ({ method, url }) =>
        method === "PUT" && url.endsWith("/owners")
          ? {
              status: 400,
              body: {
                title: "Invalid",
                errors: { owners: ["At most 50 users."] },
              },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Change owners" }),
    );
    await userEvent.click(screen.getByRole("button", { name: "Cancel" }));
    expect(screen.getByText(/carol/)).toBeInTheDocument();

    await userEvent.click(
      screen.getByRole("button", { name: "Change owners" }),
    );
    await userEvent.click(screen.getByRole("button", { name: "Save owners" }));
    expect(await screen.findByText(/At most 50 users\./)).toBeInTheDocument();
  });

  it("says when the database to edit cannot be read", async () => {
    renderApp(`${path}/edit`, administrator, [
      ({ url }) => (url.endsWith(sales.id) ? failure : undefined),
    ]);

    expect(
      await screen.findByText("The database could not be read"),
    ).toBeInTheDocument();
  });

  it("refuses an empty registration before calling the host", async () => {
    const { requests } = renderApp("/databases/new", administrator);

    await userEvent.click(
      await screen.findByRole("button", { name: "Register" }),
    );

    expect(await screen.findByText("Name the database.")).toBeInTheDocument();
    expect(screen.getByText("Choose an environment.")).toBeInTheDocument();
    expect(requests.some((request) => request.method === "POST")).toBe(false);
  });

  it("explains a slug the host refuses, and other failures", async () => {
    let calls = 0;
    renderApp("/environments", administrator, [
      ({ method }) => {
        if (method !== "PUT") {
          return undefined;
        }
        calls += 1;
        return calls === 1
          ? { status: 400, body: { title: "Invalid" } }
          : failure;
      },
    ]);

    await userEvent.type(
      await screen.findByRole("textbox", { name: "Slug" }),
      "Prod_1",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Define or reclassify" }),
    );
    expect(
      await screen.findByText(/lowercase letters and digits/),
    ).toBeInTheDocument();

    await userEvent.click(
      screen.getByRole("button", { name: "Define or reclassify" }),
    );
    expect(await screen.findByText(/The host failed\./)).toBeInTheDocument();
  });

  it("refuses an empty slug before calling the host", async () => {
    renderApp("/environments", administrator);

    await userEvent.click(
      await screen.findByRole("button", { name: "Define or reclassify" }),
    );

    expect(
      await screen.findByText("Give the environment's slug."),
    ).toBeInTheDocument();
  });

  it("says when the environments cannot be listed", async () => {
    renderApp("/environments", administrator, [
      ({ url }) =>
        url === "/api/inventory/environments" ? failure : undefined,
    ]);

    expect(await screen.findByText(/The host failed\./)).toBeInTheDocument();
  });
});
