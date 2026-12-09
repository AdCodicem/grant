import { describe, expect, it, vi } from "vitest";

import { api, ApiError, errorMessage, isStaleVersion } from "./client";
import { findPeople, searchPeople } from "./identity";
import { getSessionUser, signOut } from "./session";

function answer(
  status: number,
  body: string | null,
  type = "application/json",
) {
  vi.stubGlobal(
    "fetch",
    vi.fn(() =>
      Promise.resolve(
        new Response(body, { status, headers: { "Content-Type": type } }),
      ),
    ),
  );
}

describe("api client", () => {
  it("reads the problem details of a refused call", async () => {
    answer(
      409,
      JSON.stringify({
        title: "Database retired",
        detail: "It accepts no change.",
      }),
      "application/problem+json",
    );

    const error = await api
      .put("/api/x", {})
      .catch((caught: unknown) => caught);

    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(409);
    expect(errorMessage(error)).toBe("It accepts no change.");
  });

  it("names the status when the body is not JSON", async () => {
    answer(502, "<html>Bad gateway</html>", "text/html");

    const error = await api.get("/api/x").catch((caught: unknown) => caught);

    expect(errorMessage(error)).toBe("The request failed with status 502.");
  });

  it("survives a problem body that is not valid JSON", async () => {
    answer(500, "{ not json", "application/problem+json");

    const error = await api.get("/api/x").catch((caught: unknown) => caught);

    expect((error as ApiError).problem).toBeUndefined();
  });

  it("joins the validation messages", () => {
    const error = new ApiError(400, {
      title: "Invalid",
      errors: { port: ["Too high."], host: ["Missing."] },
    });

    expect(errorMessage(error)).toBe("Invalid Too high. Missing.");
    expect(error.fieldErrors("port")).toEqual(["Too high."]);
    expect(error.fieldErrors("name")).toEqual([]);
  });

  it("reads the errors the host keys by JSON path", () => {
    const error = new ApiError(400, {
      errors: { "$.host": ["Not a valid HostName."] },
    });

    expect(error.fieldErrors("host")).toEqual(["Not a valid HostName."]);
  });

  it("sends the version a change is made from as a strong entity tag", async () => {
    const fetch = vi.fn<(url: string, init?: RequestInit) => Promise<Response>>(
      () => Promise.resolve(new Response(null, { status: 204 })),
    );
    vi.stubGlobal("fetch", fetch);

    await api.put("/api/x", {}, "731");
    await api.post("/api/y");

    const headers = (call: number) =>
      fetch.mock.calls[call]?.[1]?.headers as Record<string, string>;
    expect(headers(0)["If-Match"]).toBe('"731"');
    expect(headers(1)["If-Match"]).toBeUndefined();
  });

  it("tells a stale version from other refusals", () => {
    expect(isStaleVersion(new ApiError(412, undefined))).toBe(true);
    expect(isStaleVersion(new ApiError(428, undefined))).toBe(true);
    expect(isStaleVersion(new ApiError(409, undefined))).toBe(false);
    expect(isStaleVersion(new Error("Offline"))).toBe(false);
  });

  it("describes errors that are not the host's", () => {
    expect(errorMessage(new Error("Offline"))).toBe("Offline");
    expect(errorMessage("nope")).toBe("Something went wrong.");
  });
});

describe("versioned removals", () => {
  it("deletes with the anti-forgery header, and the version only when there is one", async () => {
    answer(200, "{}");

    await api.delete("/api/x", "812");
    await api.delete("/api/x", null);

    const calls = vi.mocked(fetch).mock.calls;
    const [, versioned] = calls[0] ?? [];
    const [, unversioned] = calls[1] ?? [];
    expect(versioned?.method).toBe("DELETE");
    expect(versioned?.headers).toMatchObject({
      "If-Match": '"812"',
      "X-CSRF": "1",
    });
    expect(unversioned?.headers).not.toHaveProperty("If-Match");
    expect(unversioned?.headers).toMatchObject({ "X-CSRF": "1" });
  });
});

describe("people directory", () => {
  it("searches by text, and resolves repeated subjects", async () => {
    answer(200, "[]");

    await searchPeople("  Dave D ");
    await findPeople(["carol", "dave"]);

    const urls = vi.mocked(fetch).mock.calls.map(([url]) => url as string);
    expect(urls).toEqual([
      "/api/identity/people?search=Dave+D",
      "/api/identity/people?subject=carol&subject=dave",
    ]);
  });
});

describe("session", () => {
  it("rethrows a failure that is not a missing session", async () => {
    answer(500, JSON.stringify({ title: "Boom" }), "application/problem+json");

    await expect(getSessionUser()).rejects.toBeInstanceOf(ApiError);
  });

  it("goes home when the host gives no provider sign-out", async () => {
    answer(204, null);

    await expect(signOut()).resolves.toBe("/");
  });
});
