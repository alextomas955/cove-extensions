using Cove.Extensions.Shared;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // Each id fans out into a per-entity request against a third party, so an uncapped array is an
    // unbounded fan-out.
    internal const int MaxEntityIdsPerRequest = 1000;

    // The search verb becomes one search per scene against every indexer the instance has, so it
    // takes a lower bound than the other verbs. The Missing tab can search one full page, so the bound
    // is the size of its largest page.
    internal const int MaxSceneSearchIdsPerRequest = MaxMissingPerPage;

    // The bound is applied before anything is encoded, so nothing is partially applied, and the
    // refusal carries the bound so the browser can name the limit. An empty selection is refused
    // rather than enqueued, because a run that does nothing still reads as work in the host's job
    // list.
    private static BadRequestProblem? SelectionRefusal(
        int count, int bound, string tooManyCode, string named)
    {
        if (count > bound)
        {
            return new BadRequestProblem(
                tooManyCode, $"The request named more than {bound} {named}.", bound);
        }

        return count == 0
            ? new BadRequestProblem("NOTHING_SELECTED", "The request named an empty selection.")
            : null;
    }
}
