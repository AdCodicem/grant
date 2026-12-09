import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import type { AccessRequest } from "../api/access";
import {
  activeGrant,
  owner,
  pendingRequest,
  reader,
  renderApp,
  type SentRequest,
} from "../test/render";

const decidable: AccessRequest = {
  ...pendingRequest,
  actions: ["approve", "refuse"],
};

function serve(request: AccessRequest, change?: AccessRequest) {
  return ({ method, url }: SentRequest) => {
    if (method === "GET" && url === `/api/access/requests/${request.id}`) {
      return { status: 200, body: request };
    }
    if (
      method === "POST" &&
      url.startsWith(`/api/access/requests/${request.id}/`)
    ) {
      return { status: 200, body: change ?? request };
    }
    return undefined;
  };
}

describe("RequestPage", () => {
  it("shows the request, the policy that judged it and its history, by name", async () => {
    renderApp(`/requests/${activeGrant.id}`, reader, [serve(activeGrant)]);

    expect(
      await screen.findByRole("heading", {
        name: "Read access to Sales (production)",
      }),
    ).toBeInTheDocument();
    expect(screen.getByText("Monthly report")).toBeInTheDocument();
    expect(screen.getAllByText("Active").length).toBeGreaterThan(0);
    expect(
      screen.getByText(/The production policy, as it stood/),
    ).toBeInTheDocument();
    expect(screen.getByText("Never")).toBeInTheDocument();
    // The history's steps, next to the status and the submission time.
    expect(screen.getAllByText("Submitted")).toHaveLength(2);
    expect(screen.getAllByText("Approved")).toHaveLength(2);
    expect(screen.getByText("Fine for the report.")).toBeInTheDocument();
    expect(await screen.findAllByText("Carol Owner")).not.toHaveLength(0);
    expect(
      screen.queryByRole("button", { name: "Approve" }),
    ).not.toBeInTheDocument();
  });

  it("approves with an optional comment", async () => {
    const { requests } = renderApp(`/requests/${decidable.id}`, owner, [
      serve(decidable, {
        ...decidable,
        status: "approved",
        approvalsReceived: 1,
        actions: ["revoke"],
        grant: {
          state: "active",
          start: "2026-12-09T09:00:00Z",
          end: "2026-12-09T13:00:00Z",
          closedAt: null,
        },
      }),
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Approve" }),
    );
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Approve" }),
    );

    await waitFor(() => {
      const approve = requests.find((request) =>
        request.url.endsWith("/approve"),
      );
      expect(approve?.body).toEqual({ comment: null });
      expect(approve?.headers["X-CSRF"]).toBe("1");
    });
    expect(
      await screen.findByText("You approved the request."),
    ).toBeInTheDocument();
  });

  it("sends the approval's comment", async () => {
    const { requests } = renderApp(`/requests/${decidable.id}`, owner, [
      serve(decidable),
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Approve" }),
    );
    const dialog = await screen.findByRole("dialog");
    await userEvent.type(
      within(dialog).getByRole("textbox", { name: "Comment" }),
      "  Go ahead  ",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Approve" }),
    );

    await waitFor(() => {
      expect(
        requests.find((request) => request.url.endsWith("/approve"))?.body,
      ).toEqual({ comment: "Go ahead" });
    });
  });

  it("refuses only with a comment", async () => {
    const { requests } = renderApp(`/requests/${decidable.id}`, owner, [
      serve(decidable, { ...decidable, status: "refused", actions: [] }),
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Refuse" }),
    );
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Refuse" }),
    );
    expect(within(dialog).getByText("Give a comment.")).toBeInTheDocument();
    expect(requests.some((request) => request.method === "POST")).toBe(false);

    await userEvent.type(
      within(dialog).getByRole("textbox", { name: "Comment" }),
      "Read access is enough.",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Refuse" }),
    );

    await waitFor(() => {
      expect(
        requests.find((request) => request.url.endsWith("/refuse"))?.body,
      ).toEqual({ comment: "Read access is enough." });
    });
  });

  it("revokes a grant only with a reason", async () => {
    const { requests } = renderApp(`/requests/${activeGrant.id}`, owner, [
      serve({ ...activeGrant, actions: ["revoke"] }),
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Revoke" }),
    );
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Revoke" }),
    );
    expect(within(dialog).getByText("Give a reason.")).toBeInTheDocument();

    await userEvent.type(
      within(dialog).getByRole("textbox", { name: "Reason" }),
      "Incident closed",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Revoke" }),
    );

    await waitFor(() => {
      expect(
        requests.find((request) => request.url.endsWith("/revoke"))?.body,
      ).toEqual({ reason: "Incident closed" });
    });
  });

  it("shows a pending request's approvals and lapse", async () => {
    renderApp(`/requests/${pendingRequest.id}`, reader, [
      serve({ ...pendingRequest, actions: ["cancel"] }),
    ]);

    expect(await screen.findByText(/0 of 1, lapses/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Cancel" })).toBeInTheDocument();
    expect(screen.getByText("When approved")).toBeInTheDocument();
  });

  it("tells a user a request they cannot see does not exist", async () => {
    renderApp("/requests/unknown", reader, [
      ({ url }) =>
        url === "/api/access/requests/unknown" ? { status: 404 } : undefined,
    ]);

    expect(await screen.findByText("No such request")).toBeInTheDocument();
  });

  it("says when the request cannot be read", async () => {
    renderApp(`/requests/${pendingRequest.id}`, reader, [
      ({ url }) =>
        url === `/api/access/requests/${pendingRequest.id}`
          ? { status: 500, body: { title: "Boom" } }
          : undefined,
    ]);

    expect(
      await screen.findByText("The request could not be read"),
    ).toBeInTheDocument();
  });
});
