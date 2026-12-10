import { execFile, spawn, type ChildProcess } from "node:child_process";
import { randomBytes } from "node:crypto";
import { createWriteStream, mkdirSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { promisify } from "node:util";

import { startIdentityProvider } from "./identity-provider.ts";
import { hostPort, providerPort } from "./ports.ts";

// Global setup of the end-to-end tests against the real host: PostgreSQL in a container,
// migrated by Grant.MigrationService as a release migrates it, the fake OpenID Connect provider,
// then Grant.Host itself, with `dotnet run`. The returned function stops them all. The host's
// and the migrations' output goes to e2e-host/logs/, which CI keeps when a test fails.

const run = promisify(execFile);
const here = dirname(fileURLToPath(import.meta.url));
const repository = resolve(here, "../../..");
const logs = join(here, "logs");
const image = process.env.E2E_POSTGRES_IMAGE ?? "postgres:18.7";

async function waitFor(
  what: string,
  ready: () => Promise<boolean>,
  seconds: number,
) {
  const deadline = Date.now() + seconds * 1000;
  while (Date.now() < deadline) {
    if (await ready()) {
      return;
    }
    await new Promise((done) => setTimeout(done, 500));
  }
  throw new Error(`${what} did not become ready within ${String(seconds)} s.`);
}

function dotnet(
  project: string,
  env: Record<string, string>,
  log: string,
): ChildProcess {
  const child = spawn(
    "dotnet",
    ["run", "--project", join(repository, project), "--no-launch-profile"],
    {
      cwd: repository,
      env: { ...process.env, DOTNET_CLI_TELEMETRY_OPTOUT: "1", ...env },
      stdio: ["ignore", "pipe", "pipe"],
      // Its own process group: stopping it stops the application `dotnet run` started too.
      detached: true,
    },
  );
  const file = createWriteStream(join(logs, log));
  child.stdout.pipe(file);
  child.stderr.pipe(file);
  return child;
}

function exited(child: ChildProcess): Promise<number | null> {
  return new Promise((done) => {
    if (child.exitCode !== null) {
      done(child.exitCode);
    } else {
      child.once("exit", done);
    }
  });
}

export default async function globalSetup() {
  mkdirSync(logs, { recursive: true });
  const stops: (() => Promise<unknown>)[] = [];
  const teardown = async () => {
    for (const stop of stops.reverse()) {
      await stop().catch((error: unknown) => {
        console.error(error);
      });
    }
  };

  try {
    // A password made for this run: the container lives as long as the run, on localhost only.
    const password = randomBytes(18).toString("base64url");
    const { stdout: id } = await run("docker", [
      "run",
      "--detach",
      "--rm",
      "--env",
      `POSTGRES_PASSWORD=${password}`,
      "--publish",
      "127.0.0.1::5432",
      image,
    ]);
    const container = id.trim();
    stops.push(() => run("docker", ["rm", "--force", container]));
    const { stdout: published } = await run("docker", [
      "port",
      container,
      "5432/tcp",
    ]);
    const port = /:(\d+)\s*$/m.exec(published)?.[1];
    if (port === undefined) {
      throw new Error(`No port published for PostgreSQL: ${published}`);
    }
    // Over TCP: while the image initializes, its temporary server listens on the socket only.
    await waitFor(
      "PostgreSQL",
      () =>
        run("docker", [
          "exec",
          container,
          "psql",
          "-U",
          "postgres",
          "-h",
          "127.0.0.1",
          "-c",
          "select 1",
        ]).then(
          () => true,
          () => false,
        ),
      60,
    );
    const database = `Host=127.0.0.1;Port=${port};Database=postgres;Username=postgres;Password=${password}`;

    const migrations = dotnet(
      "src/Grant.MigrationService",
      {
        DOTNET_ENVIRONMENT: "Development",
        ConnectionStrings__grantdb: database,
      },
      "migrations.log",
    );
    const code = await exited(migrations);
    if (code !== 0) {
      throw new Error(
        `The migrations failed (exit code ${String(code)}): see e2e-host/logs/migrations.log.`,
      );
    }

    const provider = await startIdentityProvider(providerPort);
    stops.push(provider.close);

    const host = dotnet(
      "src/Grant.Host",
      {
        // Development: no Data Protection certificate, and OIDC metadata over plain HTTP.
        ASPNETCORE_ENVIRONMENT: "Development",
        ASPNETCORE_URLS: `http://127.0.0.1:${String(hostPort)}`,
        ConnectionStrings__grantdb: database,
        Authentication__Oidc__Authority: provider.issuer,
        Authentication__Oidc__ClientId: "grant",
        Authentication__Oidc__RequireHttpsMetadata: "false",
      },
      "host.log",
    );
    stops.push(async () => {
      if (host.exitCode === null && host.pid !== undefined) {
        process.kill(-host.pid, "SIGTERM");
        await exited(host);
      }
    });
    await waitFor(
      "Grant.Host",
      async () => {
        if (host.exitCode !== null) {
          throw new Error(
            `Grant.Host exited (code ${String(host.exitCode)}): see e2e-host/logs/host.log.`,
          );
        }
        const response = await fetch(
          `http://127.0.0.1:${String(hostPort)}/health`,
        ).catch(() => null);
        return response?.ok ?? false;
      },
      300,
    );
  } catch (error) {
    await teardown();
    throw error;
  }

  return teardown;
}
