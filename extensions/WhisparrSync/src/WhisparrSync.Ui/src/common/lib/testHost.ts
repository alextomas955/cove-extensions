/** The scripted Cove host of this UI's tests, over the routes the extension's server has. */
import {
  createTestHost,
  type RouteAnswer as AnswerOfRoute,
} from "@cove-extensions/ui-shared/testHost";

import type { CoveAuthorizationDenial, ExtensionProblemDetails } from "../../wire";
import type { WireRoute } from "../../wire/routes.gen";

export {
  type HostCall,
  neverAnswers,
  truncatedAnswer,
  webPageAnswer,
} from "@cove-extensions/ui-shared/testHost";

export type RouteAnswer<M extends AnsweredRoute["method"], Route extends string> = AnswerOfRoute<
  AnsweredRoute,
  M,
  Route
>;

/** Cove's own route for the counts of its Research view. */
interface ResearchBinsRoute {
  method: "POST";
  path: "/api/videos/match-results/bins";
  answer: readonly { outcome: string; fromPercent?: number; count: number }[];
}

type AnsweredRoute = WireRoute | ResearchBinsRoute;

const host = createTestHost<{
  route: AnsweredRoute;
  refusal: ExtensionProblemDetails | CoveAuthorizationDenial;
}>("com.alextomas955.whisparrsync");

export const { callsTo, errorAnswer, hostCalls, onRoute, resetHost } = host;

/** @public */
export const { extensionFetch } = host;
