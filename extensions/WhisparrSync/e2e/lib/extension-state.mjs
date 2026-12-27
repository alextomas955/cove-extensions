// What the extension has stored in Cove, and its worker's stop and start.
import { expect } from "@cove-extensions/e2e";

import {
  DATA_ROUTE,
  DISABLE_ROUTE,
  ENABLE_ROUTE,
  OPTIONS_KEY,
  SETTINGS_ROUTE,
} from "./contract.mjs";

/**
 * The stored options, or null while the route does not answer. An enabled extension's routes return
 * a moment after the request that enabled it.
 */
export async function readOptions(api) {
  const data = await api.get(DATA_ROUTE);
  return data.status === 200 ? JSON.parse(data.json?.[OPTIONS_KEY] ?? "{}") : null;
}

/** The stored options. Fails when the route does not answer. */
export async function storedOptions(api) {
  const options = await readOptions(api);
  expect(
    options,
    `GET ${DATA_ROUTE} did not answer with the extension's stored data`,
  ).not.toBeNull();
  return options;
}

// PascalCase, because the backend stores the blob in the spelling of its C# record.
const REFUSALS = "ImportRefusals";
const INSTANCE_SETTINGS = "InstanceSettings";
const CONNECTION = "Connection";

export function instanceSettings(options) {
  return options?.[INSTANCE_SETTINGS];
}

/** Undefined before a connection is saved. */
export function storedConnection(options) {
  return options?.[CONNECTION];
}

export async function importRefusals(api) {
  return instanceSettings(await storedOptions(api))[REFUSALS] ?? [];
}

/**
 * A null connection leaves the stored one as it is. Answers with the behaviour the server then
 * reports.
 */
export async function chooseUpgradeBehavior(api, behavior) {
  const saved = await api.put(SETTINGS_ROUTE, { connection: null, upgradeBehavior: behavior });
  expect(saved.status, `saving the upgrade behaviour failed: ${saved.text.slice(0, 300)}`).toBe(
    200,
  );
  return saved.json?.settings.upgradeBehavior;
}

/**
 * Stops and starts the extension. A started worker reads Whisparr's history on its first wake, and
 * after that only once per `PassInterval`.
 */
export async function restartWorker(api) {
  const disabled = await api.post(DISABLE_ROUTE);
  expect(
    disabled.status,
    `POST ${DISABLE_ROUTE} answered: ${String(disabled.text).slice(0, 300)}`,
  ).toBe(200);
  const enabled = await api.post(ENABLE_ROUTE);
  expect(
    enabled.status,
    `POST ${ENABLE_ROUTE} answered: ${String(enabled.text).slice(0, 300)}`,
  ).toBe(200);
}
