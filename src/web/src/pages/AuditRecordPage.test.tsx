import { screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";

import {
  auditor,
  editRecord,
  reader,
  refusedRecord,
  renderApp,
  sales,
  type SentRequest,
} from "../test/render";
import { changedFields } from "../audit/changes";

function record(answer: { status: number; body?: unknown }) {
  return ({ method, url }: SentRequest) =>
    method === "GET" && /^\/api\/audit\/records\/\d+$/.test(url)
      ? answer
      : undefined;
}

describe("AuditRecordPage", () => {
  it("shows every field of a record", async () => {
    renderApp("/audit/42", auditor, [
      record({ status: 200, body: editRecord }),
    ]);

    expect(
      await screen.findByRole("heading", { name: "Record #42" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Database edited")).toBeInTheDocument();
    expect(screen.getByText("inventory.database.edited")).toBeInTheDocument();
    expect(screen.getByText("Change")).toBeInTheDocument();
    expect(screen.getByText("Succeeded")).toBeInTheDocument();
    expect(await screen.findByText("Alice Admin")).toBeInTheDocument();
    expect(screen.getByText(editRecord.eventId)).toBeInTheDocument();
    expect(screen.getByText("203.0.113.7")).toBeInTheDocument();
    expect(screen.getByText(/Mozilla\/5\.0/)).toBeInTheDocument();
    expect(screen.getByText(editRecord.traceId ?? "")).toBeInTheDocument();
    expect(screen.getByText("a".repeat(64))).toBeInTheDocument();
    expect(screen.getByText("b".repeat(64))).toBeInTheDocument();
    expect(
      await screen.findByRole("link", { name: "Sales (production)" }),
    ).toHaveAttribute("href", `/databases/${sales.id}`);
    expect(
      screen.getByRole("cell", { name: "production" }),
    ).toBeInTheDocument();

    const changes = screen
      .getByRole("heading", { name: "Changes" })
      .closest("div") as HTMLElement;
    const row = within(changes)
      .getAllByRole("row")
      .find((item) => within(item).queryByText("host") !== null);
    if (row === undefined) {
      throw new Error("No row shows the host.");
    }
    expect(
      within(row).getByText("old-sales.internal.example"),
    ).toBeInTheDocument();
    expect(
      within(row).getByText("sales-db.internal.example"),
    ).toBeInTheDocument();

    expect(screen.getByLabelText("Details as JSON")).toHaveTextContent(
      '"environment": "production"',
    );
  });

  it("shows a record without targets or changes", async () => {
    renderApp("/audit/43", reader, [
      record({ status: 200, body: refusedRecord }),
    ]);

    expect(
      await screen.findByRole("heading", { name: "Record #43" }),
    ).toBeInTheDocument();
    expect(screen.getByText("not allowed")).toBeInTheDocument();
    expect(screen.getByText("Nothing in particular.")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Changes" })).toBeNull();
  });

  it("says when the record is not one the user may see", async () => {
    renderApp("/audit/41", reader, [record({ status: 404 })]);

    expect(await screen.findByText("No such record")).toBeInTheDocument();
  });

  it("says when the address names no record", async () => {
    renderApp("/audit/latest", reader);

    expect(await screen.findByText("No such record")).toBeInTheDocument();
  });

  it("finds the changed fields in both forms", () => {
    expect(
      changedFields({
        databaseId: "x",
        name: { previous: "A", current: "B" },
        previousProfiles: ["read"],
        profiles: ["read", "write"],
        previousEnvironment: "staging",
      }),
    ).toEqual([
      { field: "name", previous: "A", current: "B" },
      { field: "profiles", previous: ["read"], current: ["read", "write"] },
    ]);
    expect(changedFields(null)).toEqual([]);
  });
});
