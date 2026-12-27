// @ts-check
// The answers a browser spec gives in the server's place.
import { extensionRoute } from "./contract.mjs";

/** @import { Page } from "@cove-extensions/e2e" */
/** @import { AnswerOf, Method } from "../../src/WhisparrSync.Ui/src/common/lib/testRoutes.ts" */

/**
 * Answers every `method` request the page sends to `path` with what `answer` gives. An answer that
 * is a promise leaves the request waiting until it settles.
 *
 * @template {Method} M
 * @template {string} Route
 * @param {Page} page
 * @param {M} method
 * @param {Route} path the path after the extension's own prefix, with no query, such as `settings`
 * @param {(query: URLSearchParams) => AnswerOf<M, Route> | Promise<AnswerOf<M, Route>>} answer
 */
export async function answerRoute(page, method, path, answer) {
  await page.route(
    (url) => url.pathname === extensionRoute(path),
    async (route) =>
      route.request().method() === method
        ? route.fulfill({ json: await answer(new URL(route.request().url()).searchParams) })
        : route.fallback(),
  );
}
