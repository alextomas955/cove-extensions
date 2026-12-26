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
 * The extension's stored options blob, parsed, or null while the route is not answering: re-enabling
 * the extension republishes its endpoints a moment after the request that asked for it returns.
 */
export async function readOptions(api) {
  const data = await api.get(DATA_ROUTE);
  return data.status === 200 ? JSON.parse(data.json?.[OPTIONS_KEY] ?? "{}") : null;
}

/** The stored options blob, insisting the route answers. */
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

/** The stored instance settings, which every saved blob carries. */
export function instanceSettings(options) {
  return options?.[INSTANCE_SETTINGS];
}

/** The stored connection, which carries the backstop mark, or undefined before one is saved. */
export function storedConnection(options) {
  return options?.[CONNECTION];
}

/** The refusal aggregate the extension has stored, read through Cove's own bulk data route. */
export async function importRefusals(api) {
  return instanceSettings(await storedOptions(api))[REFUSALS] ?? [];
}

/** Stores one upgrade behaviour, leaving the stored credential alone, and answers with what took. */
export async function chooseUpgradeBehavior(api, behavior) {
  const saved = await api.put(SETTINGS_ROUTE, { connection: null, upgradeBehavior: behavior });
  expect(saved.status, `saving the upgrade behaviour failed: ${saved.text.slice(0, 300)}`).toBe(
    200,
  );
  return saved.json?.settings.upgradeBehavior;
}

/**
 * Stops and starts the extension. The first wake of a started worker always reads Whisparr's history,
 * and the next one that does comes a quarter of an hour later.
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
