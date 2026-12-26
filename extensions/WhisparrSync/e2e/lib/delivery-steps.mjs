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
 * A client presenting what a delivering instance presents and nothing more: the pinned build's
 * agent, the shared secret where one is given, and no Cove credential, because Whisparr holds none.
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

/** This installation's own callback secret, as the page offers it for a webhook's header. */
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

/**
 * Posts one delivery to the callback as `caller`, insisting it was not refused, and answers with
 * the response. `why` says what a refusal leaves unproven.
 */
export async function deliver(caller, body, why) {
  const delivered = await caller.post(CALLBACK_ROUTE, body);
  expect(delivered.status, `${why}: ${String(delivered.text).slice(0, 300)}`).toBeLessThan(400);
  return delivered;
}

/** The delivery a real instance sent, naming the file at `path`. */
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

/**
 * The size of the file at `path` inside the isolated Cove `cove`. The extension refuses a delivery
 * whose reported size disagrees with the file.
 */
export async function sizeOnDisk(cove, path) {
  const { output } = await cove.exec(["stat", "-c", "%s", path]);
  const size = Number(output.trim());
  expect(Number.isInteger(size) && size > 0, `stat reported ${output.trim()} for ${path}`).toBe(
    true,
  );
  return size;
}

/**
 * Places one file under the Cove root and answers with its path below the root, the path a
 * delivery reports for it, its path in Cove and its size on disk.
 */
export async function placeForDelivery(cove) {
  const tail = `whisparr/${randomUUID()}.mp4`;
  const covePath = await placeVideoUnregistered({
    container: cove.container,
    destPath: `${COVE_ROOT}/${tail}`,
  });
  return {
    tail,
    reportedPath: `${WHISPARR_ROOT}/${tail}`,
    covePath,
    size: await sizeOnDisk(cove, covePath),
  };
}
