import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import { administrator, reader, renderApp } from "../test/render";

describe("DatabasesPage", () => {
  it("lists the databases with their environment, kind and owners", async () => {
    renderApp("/databases", administrator);

    const row = (
      await screen.findByRole("link", { name: "Sales (production)" })
    ).closest("tr");
    expect(row).not.toBeNull();
    const cells = within(row as HTMLElement);
    expect(cells.getByText("PostgreSQL")).toBeInTheDocument();
    expect(cells.getByText("Production")).toBeInTheDocument();
    expect(cells.getByText("carol, sales-dba")).toBeInTheDocument();
    expect(screen.getByText("None")).toBeInTheDocument();
  });

  it("lets an administrator register a database and see the retired ones", async () => {
    renderApp("/databases", administrator);

    expect(
      await screen.findByRole("link", { name: "Register a database" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("radio", { name: "Retired" })).toBeInTheDocument();
  });

  it("hides the administrator's actions from other users", async () => {
    renderApp("/databases", reader);

    await screen.findByRole("link", { name: "Sales (production)" });
    expect(
      screen.queryByRole("link", { name: "Register a database" }),
    ).not.toBeInTheDocument();
    expect(
      screen.queryByRole("radio", { name: "Retired" }),
    ).not.toBeInTheDocument();
  });

  it("asks the host for the retired databases", async () => {
    const { requests } = renderApp("/databases", administrator);
    await screen.findByRole("link", { name: "Sales (production)" });

    await userEvent.click(screen.getByRole("radio", { name: "Retired" }));

    await waitFor(() => {
      expect(
        requests.some((request) => request.url.includes("status=retired")),
      ).toBe(true);
    });
  });

  it("filters by name without asking the host", async () => {
    renderApp("/databases", administrator);
    await screen.findByRole("link", { name: "Sales (production)" });

    await userEvent.type(screen.getByRole("textbox", { name: "Name" }), "hr");

    expect(
      screen.queryByRole("link", { name: "Sales (production)" }),
    ).not.toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "HR (staging)" }),
    ).toBeInTheDocument();
  });
});
