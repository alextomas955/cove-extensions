// Testcontainers' Ryuk container removes a stack's containers and volumes also when the test
// process is killed.
import { randomUUID } from "node:crypto";
import { join } from "node:path";
import { DockerComposeEnvironment, getContainerRuntimeClient, Wait } from "testcontainers";
import { createSharedVolume } from "./shared-volume.mjs";
import { installFromZip } from "./install-extension.mjs";
import { createApiClient } from "./apiClient.mjs";
import { networkForSlot } from "./global-setup.mjs";
import { attemptUntil } from "./poll.mjs";
import {
  highestDeclaredFloor,
  readCoveImageReference,
  readExtensionFloors,
} from "../../../scripts/cove-versions.mjs";

const COMPOSE_DIR = join(import.meta.dirname, "..", "docker");
const COMPOSE_FILE = "docker-compose.yml";

/** Where docker-compose.yml mounts the shared volume in the Cove container, as a library path. */
const SHARED_PATH = "/shared";

// A shared runner cold-starts containers more slowly than a dev machine's Docker Desktop.
export const STARTUP_TIMEOUT_MS = process.env.CI ? 240_000 : 180_000;

const COVE_PORT = 5073;

// Cove answers its health check before it has initialized its extensions, and logs this line after.
const STARTED_LOG_LINE = "Cove starting on port";

/**
 * Cove silently refuses to load an extension whose `minCoveVersion` is above its own version.
 *
 * @returns {string} a complete image reference.
 */
export function resolveCoveImage() {
  if (process.env.COVE_E2E_IMAGE) return process.env.COVE_E2E_IMAGE;
  // A reference without its registry host resolves to Docker Hub.
  const { registry, repository } = readCoveImageReference();
  // An entry without a suite must not raise the host that every suite runs against.
  const tag =
    process.env.COVE_E2E_TAG ||
    highestDeclaredFloor(readExtensionFloors((entry) => entry.e2ePath)).floor;
  return `${registry}/${repository}:${tag}`;
}

/** Removes a stack whose bring-up threw, so there is no started environment to take down. */
async function takeDown(projectName, environment) {
  const client = await getContainerRuntimeClient();
  await client.compose.down(
    { filePath: COMPOSE_DIR, files: COMPOSE_FILE, projectName, environment },
    { removeVolumes: true, timeout: 0 },
  );
}

/**
 * Each instance has a random project name and host port, so parallel runs do not collide.
 *
 * `env` sets variables that docker-compose.yml substitutes, such as `COVE_E2E_AUTH_ENABLED`.
 */
export async function startHarness({ env } = {}) {
  // Before compose, which declares the volume external and refuses to come up without it.
  const sharedVolume = await createSharedVolume();
  const projectName = `testcontainers-${randomUUID()}`;

  let environment = new DockerComposeEnvironment(COMPOSE_DIR, COMPOSE_FILE)
    .withProjectName(projectName)
    .withStartupTimeout(STARTUP_TIMEOUT_MS)
    // Keyed on container names (`<service>-<index>`), because Testcontainers ignores any other key
    // with only a log warning. `restart()` uses the same strategy.
    .withWaitStrategy(
      "cove-1",
      Wait.forAll([Wait.forHealthCheck(), Wait.forLogMessage(STARTED_LOG_LINE)]),
    )
    .withWaitStrategy("db-1", Wait.forHealthCheck());

  const composeEnv = {
    COVE_E2E_IMAGE: resolveCoveImage(),
    // Names this stack's containers on a network another stack can be on.
    COVE_E2E_STACK: randomUUID().slice(0, 8),
    COVE_E2E_NETWORK: networkForSlot(),
    COVE_E2E_SHARED_VOLUME: sharedVolume.name,
    ...env,
  };
  environment = environment.withEnvironment(composeEnv);

  let started;
  let coveContainer;
  let dbContainer;
  try {
    started = await environment.up();
    coveContainer = started.getContainer("cove-1");
    dbContainer = started.getContainer("db-1");
  } catch (failure) {
    // Testcontainers can leave the stack behind after a failure, such as a container with no host
    // port. Docker removes no volume a container still holds, so the stack goes first.
    await takeDown(projectName, composeEnv).catch(() => {});
    await sharedVolume.remove();
    throw failure;
  }

  let credentials = null;
  let hostPort = coveContainer.getMappedPort(COVE_PORT);

  // `anonymous` is for the routes that sign in, which must not get a stale token.
  const api = createApiClient(
    () => handle.baseUrl,
    () => handle.token,
  );
  const anonymous = createApiClient(() => handle.baseUrl);

  const handle = {
    /** The owner's bearer token, undefined until `bootstrapOwner()` runs. */
    token: undefined,

    /** A client for this instance as its owner. It follows a restart to the new address and token. */
    api,

    get baseUrl() {
      return `http://${coveContainer.getHost()}:${hostPort}`;
    },
    /**
     * The address for another container to call. The published port in `baseUrl` is not reachable
     * from inside the network, and the bare service name answers for every stack on it.
     */
    get internalBaseUrl() {
      return `http://cove-${composeEnv.COVE_E2E_STACK}:${COVE_PORT}`;
    },
    get container() {
      return coveContainer;
    },

    /** Needs the token `bootstrapOwner()` gives. */
    async installExtension(extension) {
      return await installFromZip({
        baseUrl: handle.baseUrl,
        token: handle.token,
        extension,
        timeoutMs: STARTUP_TIMEOUT_MS,
      });
    },

    /**
     * Restarts Cove and returns once it answers on its published port, with a new token. Its
     * extensions are initialized then, but a background worker may not have done any work.
     *
     * The port can change, so read `baseUrl` again afterwards.
     */
    async restart() {
      await coveContainer.restart();
      const { container } = await getContainerRuntimeClient();
      const cove = container.getById(coveContainer.getId());
      const readBaseUrl = async () => {
        const { NetworkSettings } = await container.inspect(cove);
        // Docker lists no port while it is binding one.
        hostPort = NetworkSettings.Ports[`${COVE_PORT}/tcp`]?.[0]?.HostPort ?? hostPort;
        return handle.baseUrl;
      };
      await waitForHostReady(readBaseUrl, { timeoutMs: STARTUP_TIMEOUT_MS });
      // An access token does not survive the restart.
      if (handle.token) {
        await handle.login();
      }
    },

    exec(command, opts) {
      return coveContainer.exec(command, opts);
    },

    /**
     * Runs a command in the database container. A failed extension migration is only a line in
     * Cove's log, so only the database shows that an enabled extension has no tables.
     *
     * Pass the statement in `opts.env`, so that it can hold quotes. psql exits 0 on an empty
     * statement, so a call without `opts` fails silently.
     */
    execDb(command, opts) {
      return dbContainer.exec(command, opts);
    },

    /**
     * Creates the first (owner) account and signs it in. `api` and `installExtension()` use its
     * token. With authentication on, Cove shows only its owner setup page until this account
     * exists.
     */
    async bootstrapOwner({ username = "e2e-owner", password = "E2eTestPassword123!" } = {}) {
      const { response, lastError } = await postUntilSettled(
        anonymous,
        "/api/auth/bootstrap-owner",
        { username, password },
        { timeoutMs: STARTUP_TIMEOUT_MS },
      );

      // A 409 means that an earlier attempt completed on the server after its client-side limit
      // expired.
      if (response?.status === 409) {
        await handle.login({ username, password });
        return;
      }

      if (!response?.ok) {
        // Cove answers an unhandled exception with an empty 500, so only its log names the cause.
        throw new Error(
          [
            `bootstrapOwner: POST /api/auth/bootstrap-owner did not succeed within ${STARTUP_TIMEOUT_MS}ms (last: ${describeAttempt(response, lastError)})`,
            "--- cove container log (tail) ---",
            await tailContainerLog(coveContainer),
          ].join("\n"),
        );
      }

      credentials = { username, password };
      handle.token = readToken(response.json, "bootstrapOwner");
    },

    /** Signs the stored owner credentials in again and replaces `token`. */
    async login({ username, password } = credentials ?? {}) {
      if (!username || !password) {
        throw new Error("login: no credentials - call bootstrapOwner() first, or pass them here");
      }
      const { response, lastError } = await postUntilSettled(
        anonymous,
        "/api/auth/login",
        { username, password },
        { timeoutMs: STARTUP_TIMEOUT_MS },
      );
      if (!response?.ok) {
        throw new Error(
          `login: POST /api/auth/login did not succeed within ${STARTUP_TIMEOUT_MS}ms (last: ${describeAttempt(response, lastError)})`,
        );
      }
      credentials = { username, password };
      handle.token = readToken(response.json, "login");
    },

    /**
     * Creates a user that Cove's row filters apply to, and returns its token without replacing the
     * handle's own. Those filters let everything through for the owner and for a call with no user.
     *
     * A content rule denies the read, because a write permission implies the matching read. The
     * caller then gets 200 and zero rows, not a 403.
     *
     * @param {object} opts
     * @param {string[]} opts.permissions - Cove permission keys to give the role.
     * @param {string[]} opts.denyReadEntityKinds - Cove entity kinds, such as `video`, that the role
     *   may not read.
     * @returns {Promise<{token: string, userId: number, roleId: number, roleName: string,
     *   username: string, password: string}>}
     */
    async createRestrictedUser({
      username = "e2e-restricted",
      password = "E2eRestrictedPassword123!",
      roleName = "e2e-restricted",
      permissions = [],
      denyReadEntityKinds = [],
    } = {}) {
      const asOwner = async (path, body) => {
        const res = await api.post(path, body);
        if (!res.ok) {
          throw new Error(
            `createRestrictedUser: POST ${path} failed (${res.status}): ${res.text || "<empty body>"}`,
          );
        }
        if (res.text && res.json === undefined) {
          throw new Error(
            `createRestrictedUser: POST ${path} answered ${res.status} with a body that is not JSON: ${res.text}`,
          );
        }
        return res.json;
      };

      const role = await asOwner("/api/roles", {
        Name: roleName,
        Description: "Restricted e2e role - no wildcard, read denied by content rule.",
        Permissions: permissions,
      });
      const roleId = requireId(role, "id", `createRestrictedUser: POST /api/roles`);

      for (const entityKind of denyReadEntityKinds) {
        await asOwner("/api/content-rules", {
          RoleId: roleId,
          EntityKind: entityKind,
          Effect: "deny",
          ScopeKind: "all",
          ScopeValue: "",
          AppliesTo: "read",
        });
      }

      const user = await asOwner("/api/users", {
        Username: username,
        Password: password,
        Roles: [roleName],
      });
      const userId = requireId(user, "id", `createRestrictedUser: POST /api/users`);

      const loginPayload = await asOwner("/api/auth/login", { username, password });
      const token = readToken(loginPayload, "createRestrictedUser login");

      return { token, userId, roleId, roleName, username, password };
    },

    /** The Docker volume at `sharedPath`. Another container that mounts it sees the same files. */
    get sharedVolume() {
      return sharedVolume.name;
    },

    sharedPath: SHARED_PATH,

    async stop() {
      // Docker removes no volume a container still holds, and `removeVolumes` covers only the
      // volumes that compose created.
      try {
        await started.down({ removeVolumes: true });
      } finally {
        await sharedVolume.remove();
      }
    },
  };

  return handle;
}

// Cove limits how often one address may call its authentication routes, so a faster retry would end in
// a refusal of its own.
const AUTH_RETRY_INTERVAL_MS = 2_000;

// Long enough for a Cove that hashes the password while it migrates its schema. bootstrapOwner accepts
// the 409 that follows when Cove completed an attempt after this limit.
const AUTH_ATTEMPT_TIMEOUT_MS = 15_000;

/** A status Cove may answer while it starts, which is no verdict on the request. */
function isTransientStatus(status) {
  return status >= 500 || status === 429;
}

function describeAttempt(response, lastError) {
  if (!response) return lastError;
  return `HTTP ${response.status}: ${response.text || "<empty body>"}`;
}

/**
 * POSTs until Cove answers with a status that is not transient, or until the deadline. The response
 * is null if there was none.
 *
 * Cove adds its built-in roles in the background after `/health` already answers 200. The bootstrap
 * route adds the Owner role too, so the two can collide, and the route then answers a bare 500. The
 * next attempt succeeds.
 */
async function postUntilSettled(
  api,
  path,
  body,
  { timeoutMs, intervalMs = AUTH_RETRY_INTERVAL_MS },
) {
  const { value, note } = await attemptUntil(
    async (signal, note) => {
      const res = await api.post(path, body, { signal }).catch((err) => {
        note(err?.message ?? String(err));
        return null;
      });
      if (!res) return null;
      if (!isTransientStatus(res.status)) return { value: res };
      note(describeAttempt(res));
      return null;
    },
    {
      timeoutMs,
      intervalMs,
      attemptTimeoutMs: AUTH_ATTEMPT_TIMEOUT_MS,
      label: "postUntilSettled",
    },
  );
  return { response: value ?? null, lastError: note };
}

/**
 * The last lines of a container's log. It never throws and never hangs, so it cannot hide the failure
 * it is called to explain.
 */
export async function tailContainerLog(container, { lines = 60, timeoutMs = 5000 } = {}) {
  try {
    const stream = await container.logs({ tail: lines });
    const chunks = [];
    stream.on("data", (chunk) => chunks.push(chunk.toString()));
    await new Promise((resolve) => {
      // An open timer or stream keeps the process alive after the last test.
      const timer = setTimeout(() => done(), timeoutMs);
      function done() {
        clearTimeout(timer);
        stream.destroy();
        resolve();
      }
      stream.once("end", done);
      stream.once("error", done);
    });
    const text = chunks.join("");
    return text || "<container produced no log output>";
  } catch (err) {
    return `<container log unavailable: ${err.message}>`;
  }
}

function requireId(payload, field, source) {
  const value = payload?.[field];
  if (typeof value !== "number") {
    throw new TypeError(
      `${source}: response carried no numeric "${field}" (top-level keys: ${Object.keys(payload ?? {}).join(", ") || "<none>"})`,
    );
  }
  return value;
}

function readToken(response, source) {
  if (typeof response?.token !== "string" || response.token.length === 0) {
    throw new TypeError(
      `${source}: response carried no usable token (top-level keys: ${Object.keys(response ?? {}).join(", ") || "<none>"})`,
    );
  }
  return response.token;
}

/**
 * Waits until `/health` answers 2xx on the published port. Cove answers 503 until it reaches its
 * database. The restart's own wait looks only inside the container, while Docker is still binding the
 * port.
 *
 * `readBaseUrl` is called before each attempt, because a busy Docker can still report the old port when
 * the restart returns.
 */
async function waitForHostReady(readBaseUrl, { timeoutMs, intervalMs = 500 }) {
  let baseUrl;
  const { settled, note } = await attemptUntil(
    async (signal, note) => {
      baseUrl = await readBaseUrl();
      const res = await fetch(`${baseUrl}/health`, { signal }).catch((err) => {
        note(err?.message ?? String(err));
        return null;
      });
      if (!res) return null;
      if (!res.ok) {
        note(`HTTP ${res.status}`);
        return null;
      }
      return { value: res };
    },
    {
      timeoutMs,
      intervalMs,
      attemptTimeoutMs: Math.min(intervalMs * 4, 5_000),
      label: "waitForHostReady",
    },
  );
  if (!settled) {
    throw new Error(
      `waitForHostReady: ${baseUrl}/health did not answer 2xx within ${timeoutMs}ms (last attempt: ${note})`,
    );
  }
}
