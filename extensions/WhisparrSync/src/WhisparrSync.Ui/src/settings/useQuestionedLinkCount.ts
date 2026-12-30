import { useQuery } from "@tanstack/react-query";

import { client } from "../wire/client.gen";
import { useAccess } from "../common/lib/useAccess";

const OUTCOME = "LinkQuestioned";

const QUESTIONED = { researchOutcomeCriterion: { value: OUTCOME, modifier: "EQUALS" } };

/** Cove's Research view of the videos whose link is in question. */
export const QUESTIONED_LINKS_HREF = `/videos?${new URLSearchParams({
  view: "research",
  // Without it, Cove adds the search words of the user's default filter.
  q: "",
  filters: JSON.stringify(QUESTIONED),
}).toString()}`;

/**
 * What is read of Cove's own `ResearchBin`. The oldest Cove that this extension runs on has neither the
 * type nor the route.
 */
interface ResearchBin {
  outcome: string;
  count: number;
}

// Cove ignores a Research criterion in `objectFilter` here, and would then go through the whole library.
const REQUEST = { filterExpression: { operator: "AND", children: [{ filter: QUESTIONED }] } };

async function countQuestionedLinks(signal: AbortSignal): Promise<number> {
  const { data: bins } = await client.post<ResearchBin[], unknown, true>({
    url: "/api/videos/match-results/bins",
    body: REQUEST,
    signal,
  });
  return bins.filter((bin) => bin.outcome === OUTCOME).reduce((sum, { count }) => sum + count, 0);
}

/**
 * The number that Cove's Research view shows for "Link in question". Zero too while there is nothing
 * to say: Cove did not count, or the account may not edit videos.
 */
export function useQuestionedLinkCount(): number {
  const { canEditVideos } = useAccess();
  const { data, isSuccess } = useQuery({
    // Under Cove's own key, so a decision in the Research view makes this number out of date too.
    queryKey: ["videos", "research-bins", REQUEST],
    queryFn: ({ signal }) => countQuestionedLinks(signal),
    enabled: canEditVideos,
    // A Cove without the route would only refuse again.
    retry: false,
  });
  return isSuccess ? data : 0;
}
