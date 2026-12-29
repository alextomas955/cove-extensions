// The deliveries Whisparr's webhook sends to Cove, and the files they name.
import { randomUUID } from "node:crypto";
import { readFileSync } from "node:fs";

import { createApiClient, expect } from "@cove-extensions/e2e";
import { placeVideoUnregistered } from "@cove-extensions/e2e/seed-media";

import {
  CALLBACK_ROUTE,
  CALLBACK_STATUS_ROUTE,
  CAPTURED_DELIVERY,
  COVE_ROOT,
  SECRET_HEADER,
  USER_AGENT,
  WHISPARR_ROOT,
} from "./contract.mjs";

/**
 * A client that sends what a real Whisparr sends: the agent of the captured delivery, the shared secret
 * when one is given, and no Cove credential.
 *
 * @param {() => string} baseUrl - read per request, because a restart can republish the container on
 *   a different host port
 * @param {{secret?: string}} presenting
 */
export function whisparrCaller(baseUrl, { secret } = {}) {
  return createApiClient(baseUrl, undefined, {
    headers: {
      "User-Agent": USER_AGENT,
      ...(secret === undefined ? {} : { [SECRET_HEADER]: secret }),
    },
  });
}

/** The callback secret, as the settings page offers it. */
export async function callbackSecret(api) {
  const status = await api.get(CALLBACK_STATUS_ROUTE);
  expect(
    status.status,
    `GET ${CALLBACK_STATUS_ROUTE} answered: ${String(status.text).slice(0, 300)}`,
  ).toBe(200);

  const secret = status.json.secret;
  expect(secret, "the callback status carried no secret").toBeTruthy();
  return secret;
}

/** Posts one delivery and fails when it was refused. `why` says what a refusal leaves unproven. */
export async function deliver(caller, body, why) {
  const delivered = await caller.post(CALLBACK_ROUTE, body);
  expect(delivered.status, `${why}: ${String(delivered.text).slice(0, 300)}`).toBeLessThan(400);
  return delivered;
}

/** The captured delivery, changed to name the file at `path`. */
export function deliveryNaming({ path, size }) {
  const body = JSON.parse(readFileSync(CAPTURED_DELIVERY, "utf8"));
  body.movieFile.path = path;
  body.movieFile.size = size;
  return body;
}

/** The scene identifier the captured delivery names. */
export function deliveredRemoteId() {
  const body = JSON.parse(readFileSync(CAPTURED_DELIVERY, "utf8"));
  return String(body.movie.stashId);
}

/** The extension refuses a delivery whose reported size is not the file's. */
export async function sizeOnDisk(cove, path) {
  const { output } = await cove.exec(["stat", "-c", "%s", path]);
  const size = Number(output.trim());
  expect(Number.isInteger(size) && size > 0, `stat reported ${output.trim()} for ${path}`).toBe(
    true,
  );
  return size;
}

/**
 * Places one file under the Cove root. `tail` is its path below the root, and `reportedPath` is the
 * path a delivery gives for it.
 */
export async function placeForDelivery(cove) {
  const tail = `whisparr/${randomUUID()}.mp4`;
  const covePath = await placeVideoUnregistered(cove, {
    destPath: `${COVE_ROOT}/${tail}`,
  });
  return {
    tail,
    reportedPath: `${WHISPARR_ROOT}/${tail}`,
    covePath,
    size: await sizeOnDisk(cove, covePath),
  };
}
