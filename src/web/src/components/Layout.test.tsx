import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";

import App from "../App";
import { leaveTo } from "../browser";
import { administrator, renderApp } from "../test/render";

vi.mock("../browser", () => ({ leaveTo: vi.fn() }));

describe("Layout", () => {
  it("signs out here, then at the provider", async () => {
    const { requests } = renderApp("/databases", administrator, [
      ({ method, url }) =>
        method === "POST" && url === "/bff/logout"
          ? {
              status: 200,
              body: {
                location: "https://identity.example/logout?id_token_hint=x",
              },
            }
          : undefined,
    ]);

    await userEvent.click(
      await screen.findByRole("button", { name: "Sign out" }),
    );

    await waitFor(() => {
      expect(leaveTo).toHaveBeenCalledWith(
        "https://identity.example/logout?id_token_hint=x",
      );
    });
    expect(
      requests.find((request) => request.url === "/bff/logout")?.headers[
        "X-CSRF"
      ],
    ).toBe("1");
  });

  it("says when the session cannot be read", async () => {
    renderApp("/databases", administrator, [
      ({ url }) =>
        url === "/bff/user"
          ? { status: 500, body: { title: "Boom" } }
          : undefined,
    ]);

    expect(
      await screen.findByText("The session could not be read"),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Sign in" })).toBeInTheDocument();
  });

  it("renders the whole app in the browser router", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn(() => Promise.resolve(new Response(null, { status: 401 }))),
    );

    render(<App />);

    expect(
      await screen.findByRole("link", { name: "Sign in" }),
    ).toBeInTheDocument();
  });
});
