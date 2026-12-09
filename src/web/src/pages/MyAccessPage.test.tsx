import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import type { AccessRequest } from "../api/access";
import {
  activeGrant,
  pendingRequest,
  reader,
  renderApp,
  type SentRequest,
} from "../test/render";

const mine: AccessRequest[] = [
  { ...pendingRequest, actions: ["cancel"] },
  { ...activeGrant, actions: ["relinquish"] },
  {
    ...pendingRequest,
    id: "0194f0c2-aaaa-7c1e-9a2f-000000000003",
    status: "refused",
    actions: [],
  },
];

function myRequests(requests: AccessRequest[] = mine) {
  return ({ method, url }: SentRequest) =>
    method === "GET" && url === "/api/access/requests"
      ? { status: 200, body: requests }
      : undefined;
}

function rowOf(text: string): HTMLElement {
  const row = screen
    .getAllByRole("row")
    .find((item) => within(item).queryByText(text) !== null);
  if (row === undefined) {
    throw new Error(`No row shows ${text}.`);
  }
  return row;
}

describe("MyAccessPage", () => {
  it("lists the user's requests and grants with their state", async () => {
    renderApp("/access", reader, [myRequests()]);

    expect(
      await screen.findByRole("heading", { name: "My access" }),
    ).toBeInTheDocument();
    expect(await screen.findByText("Pending")).toBeInTheDocument();
    expect(screen.getByText("Active")).toBeInTheDocument();
    expect(screen.getByText("Refused")).toBeInTheDocument();
    expect(screen.getAllByRole("button", { name: "Cancel" })).toHaveLength(1);
    expect(screen.getAllByRole("button", { name: "Relinquish" })).toHaveLength(
      1,
    );
    expect(
      screen.getAllByRole("link", { name: "Sales (production)" })[0],
    ).toHaveAttribute("href", `/requests/${pendingRequest.id}`);
  });

  it("shows a lapsed request and an expired grant without actions", async () => {
    renderApp("/access", reader, [
      myRequests([
        {
          ...pendingRequest,
          status: "lapsed",
          actions: [],
        },
        {
          ...activeGrant,
          grant: {
            state: "expired",
            start: "2026-12-09T09:00:00Z",
            end: "2026-12-09T17:00:00Z",
            closedAt: "2026-12-09T17:00:00Z",
          },
          actions: [],
        },
      ]),
    ]);

    expect(await screen.findByText("Lapsed")).toBeInTheDocument();
    expect(screen.getByText("Expired")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Cancel" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Relinquish" })).toBeNull();
  });

  it("cancels a pending request", async () => {
    const { requests } = renderApp("/access", reader, [
      myRequests(),
      ({ method, url }) =>
        method === "POST" && url.endsWith("/cancel")
          ? {
              status: 200,
              body: { ...pendingRequest, status: "cancelled", actions: [] },
            }
          : undefined,
    ]);

    await screen.findByText("Pending");
    await userEvent.click(
      within(rowOf("Write")).getByRole("button", { name: "Cancel" }),
    );
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Cancel the request" }),
    );

    await waitFor(() => {
      const cancel = requests.find((request) =>
        request.url.endsWith("/cancel"),
      );
      expect(cancel?.url).toBe(
        `/api/access/requests/${pendingRequest.id}/cancel`,
      );
      expect(cancel?.headers["X-CSRF"]).toBe("1");
    });
    expect(
      await screen.findByText("The request is cancelled."),
    ).toBeInTheDocument();
  });

  it("relinquishes an active grant", async () => {
    const { requests } = renderApp("/access", reader, [
      myRequests(),
      ({ method, url }) =>
        method === "POST" && url.endsWith("/relinquish")
          ? {
              status: 200,
              body: {
                ...activeGrant,
                grant: { ...activeGrant.grant, state: "relinquished" },
                actions: [],
              },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Relinquish" }),
    );
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Relinquish" }),
    );

    await waitFor(() => {
      expect(
        requests.some(
          (request) =>
            request.method === "POST" &&
            request.url === `/api/access/requests/${activeGrant.id}/relinquish`,
        ),
      ).toBe(true);
    });
  });

  it("keeps the dialog open with the host's refusal", async () => {
    renderApp("/access", reader, [
      myRequests(),
      ({ method, url }) =>
        method === "POST" && url.endsWith("/cancel")
          ? {
              status: 409,
              body: {
                title: "Request not pending",
                detail: "The request was already decided, cancelled or lapsed.",
              },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Cancel" }),
    );
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Cancel the request" }),
    );

    expect(
      await within(dialog).findByText(/already decided/),
    ).toBeInTheDocument();
    await userEvent.click(within(dialog).getByRole("button", { name: "Back" }));
  });

  it("says when the user has no request yet", async () => {
    renderApp("/access", reader);

    expect(await screen.findByText(/No request yet/)).toBeInTheDocument();
  });

  it("says when the requests cannot be listed", async () => {
    renderApp("/access", reader, [
      ({ url }) =>
        url === "/api/access/requests"
          ? { status: 500, body: { title: "Boom" } }
          : undefined,
    ]);

    expect(
      await screen.findByText("Your requests could not be listed"),
    ).toBeInTheDocument();
  });
});
