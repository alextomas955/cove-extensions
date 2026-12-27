/** The scripted Cove host of this UI's tests, over the routes the extension's server has. */
import { createTestHost } from "@cove-extensions/ui-shared/testHost";

import type { CoveAuthorizationDenial, ExtensionProblemDetails } from "../../wire";
import type { WireRoute } from "../../wire/routes.gen";
import { EXTENSION_ID } from "./extension";

export { neverAnswers, truncatedAnswer } from "@cove-extensions/ui-shared/testHost";

const host = createTestHost<{
  route: WireRoute;
  refusal: ExtensionProblemDetails | CoveAuthorizationDenial;
}>(EXTENSION_ID);

export const { callsTo, errorAnswer, hostCalls, onRoute, resetHost } = host;

/** @public */
export const { extensionFetch } = host;
