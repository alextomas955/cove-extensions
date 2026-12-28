using Cove.Extensions.Shared;
using Renamer.Jobs;

namespace Renamer.Api;

internal static class RouteInput
{
    // One chunk of a run. A preview plans every id inside the request, so the number must be limited.
    private const int MaxEntityIds = RenameRunner.ChunkEntities;

    // The plurals too, because Cove makes only "videos" and "images" singular and sends other lists as they are.
    internal static bool TryParseKind(string? entityType, out RenamerFileKind kind)
    {
        switch (entityType?.ToLowerInvariant())
        {
            case "video" or "videos": kind = RenamerFileKind.Video; return true;
            case "image" or "images": kind = RenamerFileKind.Image; return true;
            case "audio" or "audios": kind = RenamerFileKind.Audio; return true;
            case "text" or "texts": kind = RenamerFileKind.Text; return true;
            default: kind = default; return false;
        }
    }

    internal static BadRequestProblem UnsupportedEntityType() =>
        new("UNSUPPORTED_ENTITY_TYPE", "This extension does not rename that kind of entity.");

    // Null when the ids can be used.
    internal static BadRequestProblem? RefusedEntityIds(int[]? entityIds)
    {
        if (entityIds is null)
        {
            return new BadRequestProblem("MISSING_ENTITY_IDS", "The request named no entities.");
        }

        return entityIds.Length > MaxEntityIds
            ? new BadRequestProblem(
                "TOO_MANY_IDS",
                "The request named more entities than one call may carry.",
                MaxEntityIds)
            : null;
    }
}
