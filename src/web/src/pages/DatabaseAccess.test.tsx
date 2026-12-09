import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";

import type { DatabasePolicy } from "../api/access";
import type { SessionUser } from "../api/session";
import {
  activeGrant,
  administrator,
  owner,
  renderApp,
  sales,
  salesPolicy,
  type SentRequest,
} from "../test/render";

const path = `/databases/${sales.id}`;
const policyUrl = `/api/access/databases/${sales.id}/policy`;
const grantsUrl = `/api/access/databases/${sales.id}/grants`;

const stranger: SessionUser = {
  subject: "erin",
  name: "Erin Analyst",
  roles: [],
  groups: [],
};

const ownPolicy: DatabasePolicy = {
  ...salesPolicy,
  source: "database",
  approvals: 2,
  maxDuration: "04:00:00",
  version: "812",
  modifiedBy: "carol",
  modifiedAt: "2026-12-05T10:00:00Z",
};

function policy(answer: DatabasePolicy) {
  return ({ method, url }: SentRequest) =>
    method === "GET" && url === policyUrl
      ? { status: 200, body: answer }
      : undefined;
}

describe("A database's access", () => {
  it("shows the policy that decides the requests, without changes for other users", async () => {
    renderApp(path, stranger, [
      ({ url }) => (url === grantsUrl ? { status: 403 } : undefined),
    ]);

    expect(
      await screen.findByText("The production policy"),
    ).toBeInTheDocument();
    expect(screen.getByText("Never")).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Change the policy" }),
    ).not.toBeInTheDocument();
    expect(screen.queryByText("Open grants")).not.toBeInTheDocument();
  });

  it("lets an owner give the database its own policy, sending no version for the first", async () => {
    const { requests } = renderApp(path, owner, [
      ({ method, url }) =>
        method === "PUT" && url === policyUrl
          ? { status: 200, body: ownPolicy }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Change the policy" }),
    );
    await userEvent.click(screen.getByRole("radio", { name: "Two owners" }));
    const longest = screen.getByRole("textbox", { name: "Longest duration" });
    await userEvent.clear(longest);
    await userEvent.type(longest, "4");
    await userEvent.click(
      screen.getByRole("combobox", { name: "Approved by the policy alone" }),
    );
    await userEvent.click(await screen.findByRole("option", { name: "Read" }));
    const alone = screen.getByRole("textbox", {
      name: "Longest duration approved alone",
    });
    await userEvent.clear(alone);
    await userEvent.type(alone, "1");
    await userEvent.selectOptions(
      screen.getByRole("combobox", {
        name: "Longest duration approved alone unit",
      }),
      "hours",
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Save the policy" }),
    );

    await waitFor(() => {
      const put = requests.find(
        (request) => request.method === "PUT" && request.url === policyUrl,
      );
      expect(put?.body).toEqual({
        approvals: 2,
        maxDuration: "04:00:00",
        autoApproval: { upTo: "read", maxDuration: "01:00:00" },
      });
      expect(put?.headers["If-Match"]).toBeUndefined();
      expect(put?.headers["X-CSRF"]).toBe("1");
    });
    expect(
      await screen.findByText("The policy was saved."),
    ).toBeInTheDocument();
  });

  it("refuses an auto-approval longer than the longest duration", async () => {
    const { requests } = renderApp(path, owner);

    await userEvent.click(
      await screen.findByRole("button", { name: "Change the policy" }),
    );
    await userEvent.click(
      screen.getByRole("combobox", { name: "Approved by the policy alone" }),
    );
    await userEvent.click(await screen.findByRole("option", { name: "Read" }));
    await userEvent.click(
      screen.getByRole("button", { name: "Save the policy" }),
    );

    expect(
      await screen.findByText("No longer than the longest duration."),
    ).toBeInTheDocument();
    expect(requests.some((request) => request.method === "PUT")).toBe(false);
  });

  it("sends the version of the database's own policy, and offers to reload a stale one", async () => {
    let reads = 0;
    const { requests } = renderApp(path, owner, [
      ({ method, url }) => {
        if (method === "GET" && url === policyUrl) {
          reads += 1;
          return {
            status: 200,
            body: reads === 1 ? ownPolicy : { ...ownPolicy, version: "813" },
          };
        }
        if (method === "PUT" && url === policyUrl) {
          return {
            status: 412,
            body: {
              title: "Version out of date",
              detail: "Someone else changed the resource.",
            },
          };
        }
        return undefined;
      },
    ]);

    expect(
      await screen.findByText("The database's own policy"),
    ).toBeInTheDocument();
    expect(screen.getByText(/2 different owners approve/)).toBeInTheDocument();
    await userEvent.click(
      screen.getByRole("button", { name: "Change the policy" }),
    );
    await userEvent.click(
      screen.getByRole("button", { name: "Save the policy" }),
    );

    expect(
      await screen.findByText("Someone else changed this database's policy"),
    ).toBeInTheDocument();
    const put = requests.find((request) => request.method === "PUT");
    expect(put?.headers["If-Match"]).toBe('"812"');

    await userEvent.click(
      screen.getByRole("button", { name: "Reload the latest policy" }),
    );
    await waitFor(() => {
      expect(
        screen.queryByText("Someone else changed this database's policy"),
      ).toBeNull();
    });
    expect(reads).toBe(2);
    await userEvent.click(
      screen.getByRole("button", { name: "Save the policy" }),
    );
    await waitFor(() => {
      expect(
        requests
          .filter((request) => request.method === "PUT")
          .map((request) => request.headers["If-Match"]),
      ).toEqual(['"812"', '"813"']);
    });
  });

  it("removes the database's own policy with its version", async () => {
    const { requests } = renderApp(path, administrator, [
      policy(ownPolicy),
      ({ method, url }) =>
        method === "DELETE" && url === policyUrl
          ? { status: 200, body: salesPolicy }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Remove its own policy" }),
    );
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Remove" }),
    );

    await waitFor(() => {
      const remove = requests.find((request) => request.method === "DELETE");
      expect(remove?.headers["If-Match"]).toBe('"812"');
      expect(remove?.headers["X-CSRF"]).toBe("1");
    });
    expect(
      await screen.findByText(
        "The database follows its environment kind's policy again.",
      ),
    ).toBeInTheDocument();
  });

  it("shows a stale removal", async () => {
    renderApp(path, administrator, [
      policy(ownPolicy),
      ({ method, url }) =>
        method === "DELETE" && url === policyUrl
          ? { status: 428, body: { title: "Version required" } }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Remove its own policy" }),
    );
    const dialog = await screen.findByRole("dialog");
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Remove" }),
    );

    expect(
      await within(dialog).findByText(
        "Someone else changed this database's policy",
      ),
    ).toBeInTheDocument();

    await userEvent.click(
      within(dialog).getByRole("button", { name: "Reload the latest policy" }),
    );
    await waitFor(() => {
      expect(
        within(dialog).queryByText(
          "Someone else changed this database's policy",
        ),
      ).toBeNull();
    });
    expect(
      within(dialog).getByRole("button", { name: "Remove" }),
    ).toBeInTheDocument();
  });

  it("lists the open grants to an owner, who revokes them with a reason", async () => {
    const { requests } = renderApp(path, owner, [
      ({ method, url }) =>
        method === "GET" && url === grantsUrl
          ? { status: 200, body: [{ ...activeGrant, actions: ["revoke"] }] }
          : undefined,
      ({ method, url }) =>
        method === "POST" && url.endsWith("/revoke")
          ? {
              status: 200,
              body: {
                ...activeGrant,
                grant: { ...activeGrant.grant, state: "revoked" },
                actions: [],
              },
            }
          : undefined,
    ]);

    expect(await screen.findByText("Open grants")).toBeInTheDocument();
    expect(await screen.findByText("Bob Reader")).toBeInTheDocument();
    expect(screen.getByText("Monthly report")).toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Revoke" }));
    const dialog = await screen.findByRole("dialog");
    await userEvent.type(
      within(dialog).getByRole("textbox", { name: "Reason" }),
      "Report done",
    );
    await userEvent.click(
      within(dialog).getByRole("button", { name: "Revoke" }),
    );

    await waitFor(() => {
      const revoke = requests.find((request) =>
        request.url.endsWith("/revoke"),
      );
      expect(revoke?.url).toBe(`/api/access/requests/${activeGrant.id}/revoke`);
      expect(revoke?.body).toEqual({ reason: "Report done" });
    });
  });

  it("says when a database has no open grant", async () => {
    renderApp(path, administrator);

    expect(
      await screen.findByText("No scheduled or active grant."),
    ).toBeInTheDocument();
  });
});
