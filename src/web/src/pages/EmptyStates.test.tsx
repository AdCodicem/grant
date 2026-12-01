import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";

import { administrator, hr, reader, renderApp, sales } from "../test/render";

const empty = ({ url }: { url: string }) =>
  url.startsWith("/api/inventory/databases?")
    ? { status: 200, body: [] }
    : undefined;

describe("empty and partial states", () => {
  it("tells an administrator no database matches", async () => {
    renderApp("/databases", administrator, [empty]);

    expect(await screen.findByText("No database matches.")).toBeInTheDocument();
  });

  it("tells a user no database they could request matches", async () => {
    renderApp("/databases", reader, [empty]);

    expect(
      await screen.findByText("No database you could request matches."),
    ).toBeInTheDocument();
  });

  it("marks the retired databases in the list", async () => {
    renderApp("/databases", administrator, [
      ({ url }) =>
        url.startsWith("/api/inventory/databases?")
          ? {
              status: 200,
              body: [{ ...hr, retiredAt: "2026-11-30T10:00:00Z" }],
            }
          : undefined,
    ]);

    expect(await screen.findByText("Retired")).toBeInTheDocument();
  });

  it("says when a database names no secret, and lists partial owners", async () => {
    renderApp(`/databases/${sales.id}`, reader, [
      ({ url }) =>
        url.endsWith(sales.id)
          ? {
              status: 200,
              body: {
                ...sales,
                connectionSecret: null,
                owners: { users: [], groups: ["sales-dba"] },
              },
            }
          : undefined,
    ]);

    expect(await screen.findByText("None")).toBeInTheDocument();
    expect(screen.getByText("none")).toBeInTheDocument();
    expect(screen.getByText("sales-dba")).toBeInTheDocument();
  });

  it("names a user without a display name by their subject, without the administrator mark", async () => {
    renderApp("/databases", { ...reader, name: null });

    expect(await screen.findByText("bob")).toBeInTheDocument();
    expect(
      screen.queryByText(/inventory administrator/),
    ).not.toBeInTheDocument();
  });

  it("says when no environment is defined yet", async () => {
    renderApp("/environments", administrator, [
      ({ url }) =>
        url === "/api/inventory/environments"
          ? { status: 200, body: [] }
          : undefined,
    ]);

    expect(await screen.findByText("No environment yet.")).toBeInTheDocument();
  });
});
