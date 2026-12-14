import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import type { SessionUser } from "../api/session";
import {
  editRecord,
  owner,
  renderApp,
  sales,
  type SentRequest,
} from "../test/render";

const path = `/databases/${sales.id}`;

/** A user who may request the database but neither owns it nor administers the inventory. */
const developer: SessionUser = {
  subject: "dave",
  name: "Dave Developer",
  roles: [],
  groups: [],
};

function recordQueries(requests: SentRequest[]): URLSearchParams[] {
  return requests
    .filter((request) => request.url.startsWith("/api/audit/records?"))
    .map((request) => new URL(request.url, "http://localhost").searchParams);
}

const history = ({ method, url }: SentRequest) =>
  method === "GET" && url.startsWith("/api/audit/records?")
    ? { status: 200, body: { items: [editRecord], nextCursor: null } }
    : undefined;

describe("A database's history", () => {
  it("lists the records about the database in its History tab", async () => {
    const { requests, router } = renderApp(path, owner, [history]);
    await screen.findByRole("heading", { name: "Sales (production)" });
    // The history is read only once the tab opens.
    expect(recordQueries(requests)).toHaveLength(0);

    await userEvent.click(screen.getByRole("tab", { name: "History" }));

    expect(
      await screen.findByRole("table", {
        name: "History of Sales (production), newest first",
      }),
    ).toBeInTheDocument();
    expect(screen.getByText("Database edited")).toBeInTheDocument();
    expect(
      screen.getByText(
        "What was done to this database and its access, newest first.",
      ),
    ).toBeInTheDocument();
    expect(recordQueries(requests)[0]?.get("database")).toBe(sales.id);
    expect(router.state.location.search).toBe("?tab=history");
    // The database is fixed: the tab offers no database filter.
    expect(screen.queryByRole("combobox", { name: "Database" })).toBeNull();
    expect(screen.queryByText("sales-db.internal.example")).toBeNull();
  });

  it("opens on the History tab from its address and keeps the database with other filters", async () => {
    const { requests } = renderApp(`${path}?tab=history`, developer, [history]);

    expect(
      await screen.findByText(
        "Your own actions about this database, newest first.",
      ),
    ).toBeInTheDocument();
    await screen.findByRole("table");
    await userEvent.click(screen.getByRole("combobox", { name: "Outcome" }));
    await userEvent.click(
      await screen.findByRole("option", { name: "Refused" }),
    );

    await waitFor(() => {
      const query = recordQueries(requests).at(-1);
      expect(query?.get("outcome")).toBe("refused");
      expect(query?.get("database")).toBe(sales.id);
    });

    await userEvent.click(screen.getByRole("tab", { name: "Overview" }));
    expect(
      await screen.findByText("sales-db.internal.example"),
    ).toBeInTheDocument();
  });
});
