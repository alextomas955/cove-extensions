// @ts-check
// The answers a browser spec gives in the server's place.
import { extensionRoute } from "./contract.mjs";

/** @import { Page } from "@cove-extensions/e2e" */
/** @import { AnswerOf } from "../../../../shared/ui-shared/src/testHost.ts" */
/** @import { WireRoute } from "../../src/WhisparrSync.Ui/src/wire/routes.gen.ts" */

/**
 * Answers every `method` request the page sends to `path` with what `answer` gives. An answer that
 * is a promise leaves the request waiting until it settles.
 *
 * @template {WireRoute["method"]} M
 * @template {string} Route
 * @param {Page} page
 * @param {M} method
 * @param {Route} path the path after the extension's own prefix, with no query, such as `settings`
 * @param {(query: URLSearchParams, body: any) => AnswerOf<WireRoute, M, Route> | Promise<AnswerOf<WireRoute, M, Route>>} answer
 *   `body` is null for a request without one
 */
export async function answerRoute(page, method, path, answer) {
  await page.route(
    (url) => url.pathname === extensionRoute(path),
    async (route) =>
      route.request().method() === method
        ? route.fulfill({
            json: await answer(
              new URL(route.request().url()).searchParams,
              route.request().postDataJSON(),
            ),
          })
        : route.fallback(),
  );
}
