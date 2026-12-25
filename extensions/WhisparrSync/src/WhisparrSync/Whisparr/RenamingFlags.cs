namespace WhisparrSync.Whisparr;

// The two rename members of the instance's naming resource this product reads and writes. The jav
// member is neither read nor written: this product handles no jav item.
internal readonly record struct RenamingFlags(bool Movies, bool Scenes)
{
    private const string MoviesMember = "renameMovies";

    private const string ScenesMember = "renameScenes";

    public bool Any => Movies || Scenes;

    // Null unless both members answer: a body answering neither is not an instance that renames
    // nothing.
    public static RenamingFlags? In(string? naming)
        => WhisparrPayloadReader.ObjectIn(naming) is { } settings
            && WhisparrPayloadReader.Flag(settings, MoviesMember) is { } movies
            && WhisparrPayloadReader.Flag(settings, ScenesMember) is { } scenes
                ? new RenamingFlags(movies, scenes)
                : null;
}
