import { createTestHost } from "@cove-extensions/ui-shared/testHost";

import type { JobInfo } from "@cove/host/api/types";
import type { CoveAuthorizationDenial, ExtensionProblemDetails } from "../../wire";
import type { WireRoute } from "../../wire/routes.gen";
import { EXTENSION_ID } from "./extension";

export { neverAnswers, truncatedAnswer } from "@cove-extensions/ui-shared/testHost";

const host = createTestHost<{
  route: WireRoute | { method: "GET"; path: "/api/jobs/{jobId}"; answer: Partial<JobInfo> };
  refusal: ExtensionProblemDetails | CoveAuthorizationDenial;
}>(EXTENSION_ID);

export const { callsTo, errorAnswer, hostCalls, onRoute, resetHost } = host;

/** @public */
export const { extensionFetch } = host;
