using System.Text.Json.Nodes;

namespace WhisparrSync.Whisparr;

/// <summary>The two rename settings of the instance's naming resource this product handles.</summary>
/// <remarks>
/// The jav member is neither read nor written: this product handles no jav item.
/// </remarks>
internal readonly record struct RenamingFlags(bool Movies, bool Scenes)
{
    private const string MoviesMember = "renameMovies";

    private const string ScenesMember = "renameScenes";

    internal bool Any => Movies || Scenes;

    // Null unless both members answer: a body answering neither is not an instance that renames
    // nothing.
    internal static RenamingFlags? In(string? naming)
        => WhisparrPayloadReader.ObjectIn(naming) is { } settings ? In(settings) : null;

    internal static RenamingFlags? In(JsonObject naming)
        => WhisparrPayloadReader.Flag(naming, MoviesMember) is { } movies
            && WhisparrPayloadReader.Flag(naming, ScenesMember) is { } scenes
                ? new RenamingFlags(movies, scenes)
                : null;

    // Writes the members this value names and leaves the others as they are.
    internal void Set(JsonObject naming, bool enabled)
    {
        if (Movies)
        {
            naming[MoviesMember] = enabled;
        }

        if (Scenes)
        {
            naming[ScenesMember] = enabled;
        }
    }
}
