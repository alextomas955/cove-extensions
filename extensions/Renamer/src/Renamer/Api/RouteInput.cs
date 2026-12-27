using Cove.Extensions.Shared;
using Renamer.Jobs;

namespace Renamer.Api;

/// <summary>What the routes read from a request, and the bounds they hold it to.</summary>
internal static class RouteInput
{
    // Upper bound on how many ids a single /preview or /renamer request may carry. Preview plans each
    // id on the request thread and /renamer fans the same ids into one job, so a caller-supplied array
    // is an unbounded fan-out; an oversized one is refused with a 400 before any per-id work. One chunk
    // of a run, so one selection is one chunk.
    private const int MaxEntityIds = RenameRunner.ChunkEntities;

    // Maps a Cove entity-type string to a RenamerFileKind, case-insensitively. Gallery and unknown
    // types return false with the kind defaulted. Hand-written, not Enum.Parse: Cove's type strings
    // do not map one to one onto the enum names.
    //
    // The plural spellings are accepted because the host singularizes only two of its own: its
    // selection-action normalizer rewrites videos and images and passes every other list's entity
    // type through unchanged, so a bulk action on the texts or audios list arrives here as texts or
    // audios.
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

    // What is wrong with the ids a request names, or null when they can be used.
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
