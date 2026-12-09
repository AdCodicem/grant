import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import type { AccessRequest } from "../api/access";
import type { SessionUser } from "../api/session";
import {
  activeGrant,
  administrator,
  owner,
  pendingRequest,
  reader,
  renderApp,
  sales,
  salesPolicy,
  type SentRequest,
} from "../test/render";

const path = `/databases/${sales.id}`;

/** Someone who neither owns the sales database nor administers the inventory. */
const requester: SessionUser = {
  subject: "erin",
  name: "Erin Analyst",
  roles: [],
  groups: [],
};

const submitted: AccessRequest = {
  ...pendingRequest,
  id: "0194f0c2-aaaa-7c1e-9a2f-0000000000aa",
  requester: "erin",
  actions: ["cancel"],
};

function acceptSubmission(answer: AccessRequest = submitted) {
  return ({ method, url }: SentRequest) => {
    if (method === "POST" && url === "/api/access/requests") {
      return { status: 201, body: answer };
    }
    if (method === "GET" && url === `/api/access/requests/${answer.id}`) {
      return { status: 200, body: answer };
    }
    return undefined;
  };
}

async function openForm() {
  await userEvent.click(
    await screen.findByRole("button", { name: "Request access" }),
  );
  const dialog = await screen.findByRole("dialog");
  await within(dialog).findByText("The production policy decides it");
  return dialog;
}

async function typeDuration(dialog: HTMLElement, amount: string) {
  const duration = within(dialog).getByRole("textbox", { name: "Duration" });
  await userEvent.clear(duration);
  await userEvent.type(duration, amount);
}

describe("Request access", () => {
  it("asks for a profile the database offers, with the policy that decides it, then shows the request", async () => {
    const { requests, router } = renderApp(path, requester, [
      acceptSubmission(),
    ]);

    const dialog = await openForm();
    expect(within(dialog).getByText("Never")).toBeInTheDocument();
    expect(within(dialog).getByText("8 hours")).toBeInTheDocument();
    expect(
      within(dialog).queryByRole("radio", { name: /^Admin/ }),
    ).not.toBeInTheDocument();

    await userEvent.click(
      within(dialog).getByRole("radio", { name: /^Write/ }),
    );
    await typeDuration(dialog, "2");
    await userEvent.type(
      within(dialog).getByRole("textbox", { name: "Reason" }),
      "INC-4211",
    );
    expect(
      within(dialog).getByText("This request waits for an owner's approval."),
    ).toBeInTheDocument();
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Submit the request" }),
    );

    await waitFor(() => {
      expect(router.state.location.pathname).toBe(`/requests/${submitted.id}`);
    });
    const post = requests.find(
      (request) =>
        request.method === "POST" && request.url === "/api/access/requests",
    );
    expect(post?.body).toEqual({
      databaseId: sales.id,
      profile: "write",
      duration: "02:00:00",
      reason: "INC-4211",
      start: null,
    });
    expect(post?.headers["X-CSRF"]).toBe("1");
    expect(
      await screen.findByRole("heading", {
        name: "Write access to Sales (production)",
      }),
    ).toBeInTheDocument();
  });

  it("says when the policy would approve the choice at once", async () => {
    renderApp(path, requester, [
      ({ url }) =>
        url === `/api/access/databases/${sales.id}/policy`
          ? {
              status: 200,
              body: {
                ...salesPolicy,
                maxDuration: "7.00:00:00",
                autoApproval: { upTo: "read", maxDuration: "1.00:00:00" },
              },
            }
          : undefined,
    ]);

    const dialog = await openForm();
    expect(within(dialog).getByText("Read, up to 1 day")).toBeInTheDocument();
    expect(
      within(dialog).getByText("The policy approves this request at once."),
    ).toBeInTheDocument();

    await userEvent.click(
      within(dialog).getByRole("radio", { name: /^Write/ }),
    );
    expect(
      within(dialog).getByText("This request waits for an owner's approval."),
    ).toBeInTheDocument();

    await userEvent.click(within(dialog).getByRole("radio", { name: /^Read/ }));
    await typeDuration(dialog, "2");
    await userEvent.selectOptions(
      within(dialog).getByRole("combobox", { name: "Duration unit" }),
      "days",
    );
    expect(
      within(dialog).getByText("This request waits for an owner's approval."),
    ).toBeInTheDocument();
  });

  it.each([
    ["an owner", owner],
    ["a member of an owning group", reader],
    ["an inventory administrator", administrator],
  ])(
    "tells %s that the policy never approves their own request alone",
    async (_who, user) => {
      renderApp(path, user, [
        ({ url }) =>
          url === `/api/access/databases/${sales.id}/policy`
            ? {
                status: 200,
                body: {
                  ...salesPolicy,
                  autoApproval: { upTo: "read", maxDuration: "1.00:00:00" },
                },
              }
            : undefined,
      ]);

      const dialog = await openForm();
      expect(
        within(dialog).queryByText("The policy approves this request at once."),
      ).not.toBeInTheDocument();
      expect(
        within(dialog).getByText("This request waits for an owner's approval."),
      ).toBeInTheDocument();
      expect(
        within(dialog).getByText(
          /so it never approves your own requests alone/,
        ),
      ).toBeInTheDocument();

      await userEvent.click(
        within(dialog).getByRole("radio", { name: /^Write/ }),
      );
      expect(
        within(dialog).queryByText(/so it never approves your own requests/),
      ).not.toBeInTheDocument();
    },
  );

  it("bounds the duration by the policy and asks for a reason", async () => {
    const { requests } = renderApp(path, requester);

    const dialog = await openForm();
    await typeDuration(dialog, "10");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Submit the request" }),
    );

    expect(
      await within(dialog).findByText("At most 8 hours."),
    ).toBeInTheDocument();
    expect(
      within(dialog).getByText("Say why you need this access."),
    ).toBeInTheDocument();
    expect(requests.some((request) => request.method === "POST")).toBe(false);
  });

  it("schedules a start ahead", async () => {
    const { requests } = renderApp(path, requester, [acceptSubmission()]);
    const ahead = new Date(Date.now() + 2 * 86_400_000);
    ahead.setSeconds(0, 0);
    const local = new Date(ahead.getTime() - ahead.getTimezoneOffset() * 60_000)
      .toISOString()
      .slice(0, 16);

    const dialog = await openForm();
    await userEvent.click(within(dialog).getByRole("radio", { name: "Later" }));
    fireEvent.change(within(dialog).getByLabelText(/Starts at/), {
      target: { value: local },
    });
    await userEvent.type(
      within(dialog).getByRole("textbox", { name: "Reason" }),
      "Release night",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Submit the request" }),
    );

    await waitFor(() => {
      const post = requests.find((request) => request.method === "POST");
      expect(post?.body).toMatchObject({ start: ahead.toISOString() });
    });
  });

  it("refuses a start in the past", async () => {
    const { requests } = renderApp(path, requester);

    const dialog = await openForm();
    await userEvent.click(within(dialog).getByRole("radio", { name: "Later" }));
    fireEvent.change(within(dialog).getByLabelText(/Starts at/), {
      target: { value: "2020-01-01T09:00" },
    });
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Submit the request" }),
    );

    expect(
      await within(dialog).findByText("A start is ahead, at most 30 days."),
    ).toBeInTheDocument();
    expect(requests.some((request) => request.method === "POST")).toBe(false);
  });

  it("shows why the host refused the request", async () => {
    renderApp(path, requester, [
      ({ method, url }) =>
        method === "POST" && url === "/api/access/requests"
          ? {
              status: 409,
              body: {
                title: "Request already open",
                detail:
                  "You have a pending, scheduled or active request on this database: cancel or relinquish it before asking again.",
              },
            }
          : undefined,
    ]);

    const dialog = await openForm();
    await userEvent.type(
      within(dialog).getByRole("textbox", { name: "Reason" }),
      "Again",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Submit the request" }),
    );

    expect(
      await within(dialog).findByText(/cancel or relinquish it/),
    ).toBeInTheDocument();
  });

  it("offers no request on a retired database", async () => {
    renderApp(path, requester, [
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
      screen.queryByRole("button", { name: "Request access" }),
    ).not.toBeInTheDocument();
  });

  it("offers no request on a database without an owner", async () => {
    renderApp(path, administrator, [
      ({ url }) =>
        url.endsWith(sales.id)
          ? {
              status: 200,
              body: { ...sales, owners: { users: [], groups: [] } },
            }
          : undefined,
    ]);

    expect(
      await screen.findByText(/nobody can request this database/),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Request access" }),
    ).not.toBeInTheDocument();
  });

  it("says why the database's policy could not be read", async () => {
    const { requests } = renderApp(path, requester, [
      ({ method, url }) =>
        method === "GET" && url === `/api/access/databases/${sales.id}/policy`
          ? {
              status: 500,
              body: { title: "Server error", detail: "No policy today." },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Request access" }),
    );
    const dialog = await screen.findByRole("dialog");

    expect(
      await within(dialog).findByText(
        "The database's policy could not be read",
      ),
    ).toBeInTheDocument();
    expect(within(dialog).getByText("No policy today.")).toBeInTheDocument();
    expect(
      within(dialog).queryByRole("button", { name: "Submit the request" }),
    ).not.toBeInTheDocument();
    expect(requests.some((request) => request.method === "POST")).toBe(false);
  });

  it("counts the approvals a policy of two owners waits for", async () => {
    renderApp(path, requester, [
      ({ method, url }) =>
        method === "GET" && url === `/api/access/databases/${sales.id}/policy`
          ? { status: 200, body: { ...salesPolicy, approvals: 2 } }
          : undefined,
    ]);

    const dialog = await openForm();

    expect(
      within(dialog).getByText("This request waits for 2 owners' approvals."),
    ).toBeInTheDocument();
  });

  it("tells the requester when the policy approved the request at once", async () => {
    const { router } = renderApp(path, requester, [
      acceptSubmission({ ...activeGrant, id: submitted.id, requester: "erin" }),
    ]);

    const dialog = await openForm();
    await userEvent.type(
      within(dialog).getByRole("textbox", { name: "Reason" }),
      "Monthly report",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Submit the request" }),
    );

    expect(
      await screen.findByText("The policy approved your request at once."),
    ).toBeInTheDocument();
    await waitFor(() => {
      expect(router.state.location.pathname).toBe(`/requests/${submitted.id}`);
    });
  });

  it("asks for the start of a request that starts later", async () => {
    const { requests } = renderApp(path, requester);

    const dialog = await openForm();
    await userEvent.click(within(dialog).getByRole("radio", { name: "Later" }));
    await userEvent.type(
      within(dialog).getByRole("textbox", { name: "Reason" }),
      "Release night",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Submit the request" }),
    );

    expect(
      await within(dialog).findByText("Give the start."),
    ).toBeInTheDocument();
    expect(requests.some((request) => request.method === "POST")).toBe(false);
  });
});
