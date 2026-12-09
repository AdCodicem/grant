import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";

import type { AccessRequest } from "../api/access";
import { owner, pendingRequest, renderApp } from "../test/render";

const waiting: AccessRequest[] = [
  { ...pendingRequest, actions: ["approve", "refuse"] },
  {
    ...pendingRequest,
    id: "0194f0c2-aaaa-7c1e-9a2f-000000000004",
    requester: "erin",
    profile: "read",
    reason: "Quarterly audit",
    submittedAt: "2026-12-09T09:00:00Z",
    actions: ["approve", "refuse"],
  },
];

const approvals =
  (requests: AccessRequest[]) =>
  ({ method, url }: { method: string; url: string }) =>
    method === "GET" && url === "/api/access/approvals"
      ? { status: 200, body: requests }
      : undefined;

describe("ApprovalsPage", () => {
  it("lists the requests waiting for the user, oldest first, with the requesters' names", async () => {
    renderApp("/approvals", owner, [approvals(waiting)]);

    expect(
      await screen.findByRole("heading", { name: "Approvals" }),
    ).toBeInTheDocument();
    expect(
      await screen.findByText("INC-4211: fix the failed invoices"),
    ).toBeInTheDocument();
    expect(await screen.findByText("Bob Reader")).toBeInTheDocument();
    // erin never signed in: the directory does not know her, so her subject shows.
    expect(screen.getByText("erin")).toBeInTheDocument();
    const reviews = screen.getAllByRole("link", { name: "Review" });
    expect(reviews.map((link) => link.getAttribute("href"))).toEqual(
      waiting.map((request) => `/requests/${request.id}`),
    );
  });

  it("counts the waiting requests in the navigation", async () => {
    renderApp("/databases", owner, [approvals(waiting)]);

    expect(await screen.findByLabelText("2 waiting")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /Approvals/ })).toHaveAttribute(
      "href",
      "/approvals",
    );
  });

  it("shows no count and an empty list when nothing waits", async () => {
    renderApp("/approvals", owner);

    expect(
      await screen.findByText("No request waits for your decision."),
    ).toBeInTheDocument();
    expect(screen.queryByLabelText(/waiting/)).not.toBeInTheDocument();
  });

  it("says when the approvals cannot be listed", async () => {
    renderApp("/approvals", owner, [
      ({ url }) =>
        url === "/api/access/approvals"
          ? { status: 500, body: { title: "Boom" } }
          : undefined,
    ]);

    expect(
      await screen.findByText("The approvals could not be listed"),
    ).toBeInTheDocument();
  });
});
