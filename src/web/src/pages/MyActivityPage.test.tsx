import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import {
  reader,
  refusedRecord,
  renderApp,
  type SentRequest,
} from "../test/render";

function recordQueries(requests: SentRequest[]): URLSearchParams[] {
  return requests
    .filter((request) => request.url.startsWith("/api/audit/records?"))
    .map((request) => new URL(request.url, "http://localhost").searchParams);
}

const mine = ({ method, url }: SentRequest) =>
  method === "GET" && url.startsWith("/api/audit/records?")
    ? { status: 200, body: { items: [refusedRecord], nextCursor: null } }
    : undefined;

describe("MyActivityPage", () => {
  it("lists the user's own actions", async () => {
    const { requests } = renderApp("/databases", reader, [mine]);

    await userEvent.click(
      await screen.findByRole("link", { name: "My activity" }),
    );

    expect(
      await screen.findByRole("heading", { name: "My activity" }),
    ).toBeInTheDocument();
    expect(
      await screen.findByRole("table", { name: "Your actions, newest first" }),
    ).toBeInTheDocument();
    expect(screen.getByText("Call refused")).toBeInTheDocument();
    expect(recordQueries(requests)[0]?.get("actor")).toBe("bob");
    // The actor is fixed: the screen offers no actor filter.
    expect(screen.queryByLabelText("Actor", { selector: "input" })).toBeNull();
  });

  it("keeps the actor whatever the address says, and exports only the user's actions", async () => {
    const { requests } = renderApp("/activity?actor=alice", reader, [mine]);
    await screen.findByRole("table");

    expect(recordQueries(requests)[0]?.get("actor")).toBe("bob");
    expect(screen.getByRole("link", { name: "Export as CSV" })).toHaveAttribute(
      "href",
      "/api/audit/records/export?actor=bob&format=csv",
    );

    await userEvent.click(screen.getByRole("combobox", { name: "Category" }));
    await userEvent.click(
      await screen.findByRole("option", { name: "Security" }),
    );
    await waitFor(() => {
      const query = recordQueries(requests).at(-1);
      expect(query?.get("category")).toBe("security");
      expect(query?.get("actor")).toBe("bob");
    });
  });
});
