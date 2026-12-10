import {
  createHash,
  createSign,
  generateKeyPairSync,
  randomBytes,
} from "node:crypto";
import { createServer, type IncomingMessage, type Server } from "node:http";

// A fake OpenID Connect provider for the end-to-end tests against the real host, playing the
// part Keycloak plays on the Aspire stack: discovery, keys, authorization (code with PKCE),
// tokens (with refresh), user info and end session. Nobody types a password: the browser names
// the user it signs in as in a cookie, `userCookie`, that the tests set (see fixtures.ts). It
// listens on localhost only and lives as long as the test run.

/** A user as the provider describes them in its ID tokens. */
export interface ProviderUser {
  subject: string;
  name: string;
  email: string;
  roles: string[];
  groups: string[];
}

/** The cookie that names the user who signs in next: base64url JSON of a `ProviderUser`. */
export const userCookie = "grant-e2e-user";

export const clientId = "grant";

const tokenLifetimeSeconds = 300;

interface Code {
  user: ProviderUser;
  nonce: string | undefined;
  challenge: string | undefined;
  redirectUri: string;
}

interface Reply {
  status: number;
  location?: string;
  body?: unknown;
}

const reply = (status: number, body: unknown): Reply => ({ status, body });

export interface IdentityProvider {
  issuer: string;
  close: () => Promise<void>;
}

const base64url = (value: Buffer | string) =>
  Buffer.from(value).toString("base64url");
const token = () => randomBytes(32).toString("base64url");

function readBody(request: IncomingMessage): Promise<string> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = [];
    request.on("data", (chunk: Buffer) => chunks.push(chunk));
    request.on("end", () => {
      resolve(Buffer.concat(chunks).toString("utf8"));
    });
    request.on("error", reject);
  });
}

function userFrom(request: IncomingMessage): ProviderUser | null {
  const cookie = (request.headers.cookie ?? "")
    .split(";")
    .map((part) => part.trim())
    .find((part) => part.startsWith(`${userCookie}=`));
  if (cookie === undefined) {
    return null;
  }
  return JSON.parse(
    Buffer.from(cookie.slice(userCookie.length + 1), "base64url").toString(
      "utf8",
    ),
  ) as ProviderUser;
}

/** Starts the provider on `port`; its issuer is `http://localhost:<port>`. */
export async function startIdentityProvider(
  port: number,
): Promise<IdentityProvider> {
  const issuer = `http://localhost:${String(port)}`;
  const { privateKey, publicKey } = generateKeyPairSync("rsa", {
    modulusLength: 2048,
  });
  const keyId = "e2e";
  const jwk = {
    ...publicKey.export({ format: "jwk" }),
    kid: keyId,
    use: "sig",
    alg: "RS256",
  };
  const codes = new Map<string, Code>();
  const refreshTokens = new Map<string, ProviderUser>();
  const accessTokens = new Map<string, ProviderUser>();

  const sign = (claims: Record<string, unknown>) => {
    const header = base64url(
      JSON.stringify({ alg: "RS256", typ: "JWT", kid: keyId }),
    );
    const payload = base64url(JSON.stringify(claims));
    const signature = createSign("RSA-SHA256")
      .update(`${header}.${payload}`)
      .sign(privateKey)
      .toString("base64url");
    return `${header}.${payload}.${signature}`;
  };

  const tokens = (user: ProviderUser, nonce: string | undefined) => {
    const now = Math.floor(Date.now() / 1000);
    const accessToken = token();
    const refreshToken = token();
    accessTokens.set(accessToken, user);
    refreshTokens.set(refreshToken, user);
    return {
      access_token: accessToken,
      token_type: "Bearer",
      expires_in: tokenLifetimeSeconds,
      refresh_token: refreshToken,
      id_token: sign({
        iss: issuer,
        aud: clientId,
        sub: user.subject,
        name: user.name,
        email: user.email,
        roles: user.roles,
        groups: user.groups,
        iat: now,
        nbf: now,
        exp: now + tokenLifetimeSeconds,
        ...(nonce === undefined ? {} : { nonce }),
      }),
    };
  };

  const server: Server = createServer((request, response) => {
    const url = new URL(request.url ?? "/", issuer);
    const write = ({ status, location, body }: Reply) => {
      response.writeHead(status, {
        "Cache-Control": "no-store",
        ...(location === undefined ? {} : { Location: location }),
        ...(body === undefined ? {} : { "Content-Type": "application/json" }),
      });
      response.end(body === undefined ? undefined : JSON.stringify(body));
    };

    const answer = async (): Promise<Reply> => {
      switch (`${request.method ?? ""} ${url.pathname}`) {
        case "GET /.well-known/openid-configuration":
          return reply(200, {
            issuer,
            authorization_endpoint: `${issuer}/authorize`,
            token_endpoint: `${issuer}/token`,
            userinfo_endpoint: `${issuer}/userinfo`,
            end_session_endpoint: `${issuer}/logout`,
            jwks_uri: `${issuer}/jwks`,
            response_types_supported: ["code"],
            response_modes_supported: ["query", "form_post"],
            grant_types_supported: ["authorization_code", "refresh_token"],
            subject_types_supported: ["public"],
            id_token_signing_alg_values_supported: ["RS256"],
            code_challenge_methods_supported: ["S256"],
          });
        case "GET /jwks":
          return reply(200, { keys: [jwk] });
        case "GET /authorize": {
          const user = userFrom(request);
          const redirectUri = url.searchParams.get("redirect_uri");
          if (user === null || redirectUri === null) {
            return reply(400, { error: "invalid_request" });
          }
          const code = token();
          codes.set(code, {
            user,
            nonce: url.searchParams.get("nonce") ?? undefined,
            challenge: url.searchParams.get("code_challenge") ?? undefined,
            redirectUri,
          });
          // The code comes back in the query, whatever response_mode asked: the host's handler
          // takes a code (never a token) from a GET.
          const callback = new URL(redirectUri);
          callback.searchParams.set("code", code);
          const state = url.searchParams.get("state");
          if (state !== null) {
            callback.searchParams.set("state", state);
          }
          return { status: 302, location: callback.toString() };
        }
        case "POST /token": {
          const form = new URLSearchParams(await readBody(request));
          if (form.get("grant_type") === "authorization_code") {
            const code = codes.get(form.get("code") ?? "");
            codes.delete(form.get("code") ?? "");
            // PKCE: the verifier hashes to the challenge the authorization request carried.
            const challenge = createHash("sha256")
              .update(form.get("code_verifier") ?? "")
              .digest("base64url");
            const redeemable =
              code?.redirectUri === form.get("redirect_uri") &&
              code.challenge === challenge;
            return code !== undefined && redeemable
              ? reply(200, tokens(code.user, code.nonce))
              : reply(400, { error: "invalid_grant" });
          }
          if (form.get("grant_type") === "refresh_token") {
            // Refresh tokens rotate: the one used is spent.
            const user = refreshTokens.get(form.get("refresh_token") ?? "");
            refreshTokens.delete(form.get("refresh_token") ?? "");
            return user === undefined
              ? reply(400, { error: "invalid_grant" })
              : reply(200, tokens(user, undefined));
          }
          return reply(400, { error: "unsupported_grant_type" });
        }
        case "GET /userinfo": {
          const bearer = /^Bearer (.+)$/.exec(
            request.headers.authorization ?? "",
          )?.[1];
          const user = accessTokens.get(bearer ?? "");
          return user === undefined
            ? reply(401, { error: "invalid_token" })
            : reply(200, {
                sub: user.subject,
                name: user.name,
                email: user.email,
              });
        }
        case "GET /logout": {
          const back = url.searchParams.get("post_logout_redirect_uri");
          return back === null
            ? { status: 200 }
            : { status: 302, location: back };
        }
        default:
          return reply(404, { error: "not_found" });
      }
    };
    answer().then(write, (error: unknown) => {
      write(reply(500, { error: String(error) }));
    });
  });

  await new Promise<void>((resolve, reject) => {
    server.once("error", reject);
    server.listen(port, resolve);
  });

  return {
    issuer,
    close: () =>
      new Promise((resolve) => {
        server.closeAllConnections();
        server.close(() => {
          resolve();
        });
      }),
  };
}
