import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import type { AuditRecordPage, IntegrityReport } from "../api/audit";
import {
  administrator,
  auditor,
  editRecord,
  reader,
  refusedRecord,
  renderApp,
  sales,
  type SentRequest,
} from "../test/render";

/** The host's pages of records: the first page, then the page `before` its cursor. */
function auditRecords(pages: Record<string, AuditRecordPage>) {
  return ({ method, url }: SentRequest) => {
    if (method !== "GET" || !url.startsWith("/api/audit/records")) {
      return undefined;
    }
    const before =
      new URL(url, "http://localhost").searchParams.get("before") ?? "first";
    const page = pages[before];
    return page === undefined ? undefined : { status: 200, body: page };
  };
}

const onePage = auditRecords({
  first: { items: [refusedRecord, editRecord], nextCursor: null },
});

function recordQueries(requests: SentRequest[]): URLSearchParams[] {
  return requests
    .filter((request) => request.url.startsWith("/api/audit/records"))
    .map((request) => new URL(request.url, "http://localhost").searchParams);
}

async function choose(label: string, option: string | RegExp) {
  await userEvent.click(screen.getByRole("combobox", { name: label }));
  await userEvent.click(await screen.findByRole("option", { name: option }));
}

const intact: IntegrityReport = {
  intact: true,
  checked: 43,
  anchorSequence: 0,
  anchorHash: "0".repeat(64),
  lastSequence: 43,
  firstBrokenSequence: null,
};

describe("AuditTrailPage", () => {
  it("lists the records newest first, with labels and raw action names", async () => {
    renderApp("/audit", auditor, [onePage]);

    expect(
      await screen.findByRole("heading", { name: "Audit trail" }),
    ).toBeInTheDocument();
    const table = await screen.findByRole("table", {
      name: "Audit records, newest first",
    });
    const [newest, older, ...rest] = within(table).getAllByRole("row").slice(1);
    if (newest === undefined || older === undefined) {
      throw new Error("Two records expected.");
    }
    expect(rest).toHaveLength(0);
    expect(within(newest).getByText("Call refused")).toBeVisible();
    expect(
      within(newest).getByText("security.call.refused"),
    ).toBeInTheDocument();
    expect(within(newest).getByText("Refused")).toBeInTheDocument();
    expect(
      within(older).getByText("inventory.database.edited"),
    ).toBeInTheDocument();
    expect(
      within(older).getByRole("link", {
        name: "Database edited",
      }),
    ).toHaveAttribute("href", "/audit/42");
    expect(
      await within(older).findByRole("link", {
        name: "Sales (production)",
      }),
    ).toHaveAttribute("href", `/databases/${sales.id}`);
    expect(await within(older).findByText("Alice Admin")).toBeInTheDocument();
    expect(screen.getByText("2 records shown")).toBeInTheDocument();
  });

  it("sends every filter in the query string", async () => {
    const { requests } = renderApp("/audit", auditor, [onePage]);
    await screen.findByRole("table");

    fireEvent.change(screen.getByLabelText("From"), {
      target: { value: "2026-12-01" },
    });
    fireEvent.change(screen.getByLabelText("To"), {
      target: { value: "2026-12-09" },
    });
    await choose("Database", "Sales (production)");
    await choose("Action", /inventory\.database\.edited/);
    await choose("Category", "Change");
    await choose("Outcome", "Succeeded");
    await userEvent.type(
      screen.getByLabelText("Actor", { selector: "input" }),
      "alice{Enter}",
    );

    await waitFor(() => {
      const query = recordQueries(requests).at(-1);
      expect(query?.get("actor")).toBe("alice");
    });
    const query = recordQueries(requests).at(-1) ?? new URLSearchParams();
    expect(query.get("from")).toBe(new Date(2026, 11, 1).toISOString());
    // The last day is included: the period ends when the next one starts.
    expect(query.get("to")).toBe(new Date(2026, 11, 10).toISOString());
    expect(query.get("database")).toBe(sales.id);
    expect(query.get("action")).toBe("inventory.database.edited");
    expect(query.get("category")).toBe("change");
    expect(query.get("outcome")).toBe("succeeded");
    expect(query.get("before")).toBeNull();

    await userEvent.click(
      screen.getByRole("button", { name: "Clear the filters" }),
    );
    await waitFor(() => {
      expect([...(recordQueries(requests).at(-1) ?? [])]).toEqual([]);
    });
  });

  it("reads the filters from the page's address", async () => {
    const { requests } = renderApp(
      "/audit?category=security&outcome=refused&actor=bob&category=bogus",
      auditor,
      [onePage],
    );
    await screen.findByRole("table");

    const query = recordQueries(requests)[0];
    expect(query?.get("category")).toBe("security");
    expect(query?.get("outcome")).toBe("refused");
    expect(query?.get("actor")).toBe("bob");
    expect(screen.getByLabelText("Actor", { selector: "input" })).toHaveValue(
      "bob",
    );
  });

  it("loads older records with the cursor", async () => {
    const older = { ...editRecord, sequence: 7, eventId: "older" };
    const { requests } = renderApp("/audit", auditor, [
      auditRecords({
        first: { items: [refusedRecord, editRecord], nextCursor: 42 },
        "42": { items: [older], nextCursor: null },
      }),
    ]);
    await screen.findByText("2 records shown, older ones follow");

    await userEvent.click(screen.getByRole("button", { name: "Load more" }));

    expect(await screen.findByText("3 records shown")).toBeInTheDocument();
    expect(screen.getByText("#7")).toBeInTheDocument();
    expect(recordQueries(requests).at(-1)?.get("before")).toBe("42");
    expect(screen.queryByRole("button", { name: "Load more" })).toBeNull();
  });

  it("exports the records that match the filters", async () => {
    renderApp("/audit?category=security&outcome=refused", auditor, [onePage]);
    await screen.findByRole("table");

    expect(
      screen.getByRole("link", { name: "Export as JSON Lines" }),
    ).toHaveAttribute(
      "href",
      "/api/audit/records/export?category=security&outcome=refused&format=jsonl",
    );
    const csv = screen.getByRole("link", { name: "Export as CSV" });
    expect(csv).toHaveAttribute(
      "href",
      "/api/audit/records/export?category=security&outcome=refused&format=csv",
    );
    expect(csv).toHaveAttribute("download");
  });

  it("checks the chain's integrity for an auditor", async () => {
    const { requests } = renderApp("/audit", auditor, [
      onePage,
      ({ url }) =>
        url === "/api/audit/integrity"
          ? { status: 200, body: intact }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Check the integrity" }),
    );

    expect(await screen.findByText("The chain is intact")).toBeInTheDocument();
    expect(
      screen.getByText("43 records checked, from #1 to #43."),
    ).toBeInTheDocument();
    expect(
      requests.filter((request) => request.url === "/api/audit/integrity"),
    ).toHaveLength(1);
  });

  it("says where the chain breaks", async () => {
    renderApp("/audit", administrator, [
      onePage,
      ({ url }) =>
        url === "/api/audit/integrity"
          ? {
              status: 200,
              body: {
                ...intact,
                intact: false,
                checked: 11,
                firstBrokenSequence: 12,
              },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Check the integrity" }),
    );

    expect(await screen.findByText("The chain is broken")).toBeInTheDocument();
    expect(screen.getByText(/It breaks at record #12/)).toBeInTheDocument();
  });

  it("offers the trail but not the integrity check to other users", async () => {
    renderApp("/audit", reader, [onePage]);

    expect(
      await screen.findByText(
        "Your own actions and the actions about the databases you own, newest first.",
      ),
    ).toBeInTheDocument();
    await screen.findByRole("table");
    expect(
      screen.queryByRole("button", { name: "Check the integrity" }),
    ).toBeNull();
    const nav = screen.getByRole("navigation", { name: "Main" });
    expect(
      within(nav).getByRole("link", { name: "Audit trail" }),
    ).toHaveAttribute("href", "/audit");
    expect(screen.getByRole("link", { name: "My activity" })).toHaveAttribute(
      "href",
      "/activity",
    );
  });

  it("says when no record matches", async () => {
    renderApp("/audit?outcome=failed", auditor, [
      auditRecords({ first: { items: [], nextCursor: null } }),
    ]);

    expect(await screen.findByText("No record matches.")).toBeInTheDocument();
  });

  it("says when the records cannot be listed", async () => {
    renderApp("/audit", auditor, [
      ({ url }) =>
        url.startsWith("/api/audit/records")
          ? { status: 500, body: { title: "Boom" } }
          : undefined,
    ]);

    expect(
      await screen.findByText("The records could not be listed"),
    ).toBeInTheDocument();
  });

  it("says when no record is there yet", async () => {
    renderApp("/audit", auditor, [
      auditRecords({ first: { items: [], nextCursor: null } }),
    ]);

    expect(await screen.findByText("No record yet.")).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Clear the filters" }),
    ).toBeNull();
  });

  it("keeps the records shown when the next ones cannot be listed", async () => {
    renderApp("/audit", auditor, [
      ({ url }) =>
        url.startsWith("/api/audit/records?before=")
          ? { status: 500, body: { title: "Boom" } }
          : undefined,
      auditRecords({
        first: { items: [refusedRecord, editRecord], nextCursor: 42 },
      }),
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Load more" }),
    );

    expect(
      await screen.findByText("The next records could not be listed"),
    ).toBeInTheDocument();
    expect(screen.queryByText("The records could not be listed")).toBeNull();
    expect(screen.getByText("Boom")).toBeInTheDocument();
    expect(
      screen.getByText("2 records shown, older ones follow"),
    ).toBeInTheDocument();
  });

  it("shows an unknown action, a request and an unknown target by their raw names", async () => {
    const legacy = {
      ...editRecord,
      sequence: 9,
      eventId: "legacy",
      action: "inventory.legacy.thing",
      targets: [
        { type: "request", id: "req-1" },
        { type: "widget", id: "w-1" },
      ],
    };
    renderApp("/audit", auditor, [
      auditRecords({ first: { items: [legacy], nextCursor: null } }),
    ]);

    const table = await screen.findByRole("table");
    // The raw name is the label: it is not repeated under it.
    expect(
      within(table).getByRole("link", { name: "inventory.legacy.thing" }),
    ).toHaveAttribute("href", "/audit/9");
    expect(within(table).getAllByText("inventory.legacy.thing")).toHaveLength(
      1,
    );
    expect(
      within(table).getByRole("link", { name: "Request" }),
    ).toHaveAttribute("href", "/requests/req-1");
    expect(within(table).getByText("w-1")).toBeInTheDocument();
    expect(within(table).getByText(/widget/)).toBeInTheDocument();
    expect(screen.getByText("1 record shown")).toBeInTheDocument();
  });

  it("offers a database and an action from the address that it does not know", async () => {
    const { requests } = renderApp(
      "/audit?database=gone-database&action=inventory.legacy.thing&from=yesterday",
      auditor,
      [onePage],
    );
    await screen.findByRole("table");

    const query = recordQueries(requests)[0];
    expect(query?.get("database")).toBe("gone-database");
    expect(query?.get("action")).toBe("inventory.legacy.thing");
    // A day the screen cannot read is left out.
    expect(query?.get("from")).toBeNull();
    expect(screen.getByRole("combobox", { name: "Database" })).toHaveValue(
      "gone-database",
    );
    expect(screen.getByRole("combobox", { name: "Action" })).toHaveValue(
      "inventory.legacy.thing",
    );
    expect(screen.getByLabelText("From")).toHaveValue("");

    await userEvent.click(screen.getByRole("combobox", { name: "Action" }));
    const other = await screen.findByRole("option", {
      name: "inventory.legacy.thing",
    });
    expect(other).toBeInTheDocument();
  });

  it("removes a filter its field no longer holds", async () => {
    const { requests } = renderApp(
      "/audit?from=2026-12-01&actor=bob",
      auditor,
      [onePage],
    );
    await screen.findByRole("table");
    expect(recordQueries(requests)[0]?.get("from")).not.toBeNull();

    fireEvent.change(screen.getByLabelText("From"), { target: { value: "" } });
    const actor = screen.getByLabelText("Actor", { selector: "input" });
    await userEvent.clear(actor);
    await userEvent.tab();

    await waitFor(() => {
      expect([...(recordQueries(requests).at(-1) ?? [])]).toEqual([]);
    });
    expect(
      screen.queryByRole("button", { name: "Clear the filters" }),
    ).toBeNull();
  });

  it("finds the actor in the people directory", async () => {
    const { requests } = renderApp("/audit", auditor, [
      onePage,
      ({ url }) =>
        url.startsWith("/api/identity/people?search=svc")
          ? {
              status: 200,
              body: [{ subject: "svc-backup", name: null, email: null }],
            }
          : undefined,
    ]);
    await screen.findByRole("table");
    const actor = screen.getByLabelText("Actor", { selector: "input" });

    await userEvent.type(actor, "car");
    const carol = await screen.findByRole("option", { name: /Carol Owner/ });
    expect(carol).toHaveTextContent("carol@example.com · carol");
    await userEvent.click(carol);

    await waitFor(() => {
      expect(recordQueries(requests).at(-1)?.get("actor")).toBe("carol");
    });
    // A new value starts the field over.
    const field = screen.getByLabelText("Actor", { selector: "input" });
    expect(field).toHaveValue("carol");

    await userEvent.clear(field);
    await userEvent.type(field, "svc");
    // A subject the directory knows no name or email for shows the subject alone.
    const service = await screen.findByRole("option", { name: /svc-backup/ });
    expect(service.textContent).toBe("svc-backupsvc-backup");
  });

  it("says when the integrity cannot be checked", async () => {
    renderApp("/audit", auditor, [
      onePage,
      ({ url }) =>
        url === "/api/audit/integrity"
          ? { status: 500, body: { title: "Chain unavailable" } }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Check the integrity" }),
    );

    expect(
      await screen.findByText("The integrity could not be checked"),
    ).toBeInTheDocument();
    expect(screen.getByText("Chain unavailable")).toBeInTheDocument();
  });

  it("says when the chain holds no record yet", async () => {
    renderApp("/audit", auditor, [
      onePage,
      ({ url }) =>
        url === "/api/audit/integrity"
          ? {
              status: 200,
              body: { ...intact, checked: 0, lastSequence: null },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Check the integrity" }),
    );

    expect(await screen.findByText("The chain is intact")).toBeInTheDocument();
    expect(
      screen.getByText("The chain holds no record yet."),
    ).toBeInTheDocument();
    expect(screen.getByText("0".repeat(64))).toBeInTheDocument();
  });

  it("says the chain is broken when the host names no record", async () => {
    renderApp("/audit", auditor, [
      onePage,
      ({ url }) =>
        url === "/api/audit/integrity"
          ? {
              status: 200,
              body: { ...intact, intact: false, checked: 0 },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Check the integrity" }),
    );

    expect(
      await screen.findByText(/It breaks at record #\?/),
    ).toBeInTheDocument();
  });
});
