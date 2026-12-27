using Cove.Extensions.Shared;

namespace WhisparrSync.Api;

internal static class SelectionInput
{
    // As Cove's selection bar passes it. The bar matches an action's declared types by exact
    // string, so a singular spelling makes the button not appear, with no error.
    internal const string StudiosType = "studios";

    internal const string PerformersType = "performers";

    // Singular, because the bar turns the videos plural into the singular. The plural makes the
    // button not appear, with no error.
    internal const string VideosType = "video";

    // Each id costs at least one request to Whisparr.
    internal const int MaxEntityIdsPerRequest = 1000;

    // One search per scene goes to every indexer Whisparr has. The Missing tab can search one full
    // page, so the bound is its largest page.
    internal const int MaxSceneSearchIdsPerRequest = RouteInput.MaxMissingPerPage;

    // The refusal carries the bound, so the browser can name it. An empty selection is refused,
    // because a run that does nothing still shows in Cove's job list.
    internal static BadRequestProblem? RefusalOf(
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
