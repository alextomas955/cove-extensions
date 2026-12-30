using System.Text.Json.Nodes;

namespace WhisparrSync.Tests.TestSupport;

internal sealed partial class WhisparrDouble
{
    public const string MovieStudio = "11111111-1111-4111-8111-11111111aaaa";

    public const string MoviePerformer = "22222222-2222-4222-8222-22222222aaaa";

    /// <summary>Adds a feature movie to Whisparr, with every detail that Whisparr can have of one.</summary>
    /// <param name="tmdbId">Its number on TMDb, or null.</param>
    /// <param name="tpdbId">Its code on ThePornDB, or null. Whisparr then names the movie by it.</param>
    public JsonObject HoldsMovie(int? tmdbId = 4711, string? tpdbId = null, bool monitored = true)
    {
        var row = Holds(new KnownScene("a movie", "The Paper Kite", "2021-05-06", null, []), monitored);
        row["itemType"] = "movie";
        row.Remove("stashId");
        row["overview"] = "Two friends look for a kite.";
        row["website"] = "https://movies.example.test/paper-kite";
        row["studioForeignId"] = MovieStudio;
        row["performerForeignIds"] = new JsonArray(MoviePerformer);
        NamesMovie(row, tmdbId, tpdbId);
        return row;
    }

    /// <summary>Gives the movie other ids, as a refresh in Whisparr can.</summary>
    public static string NamesMovie(JsonObject movie, int? tmdbId, string? tpdbId)
    {
        var foreignId = tpdbId is null ? Spelled(tmdbId!.Value) : "tpdbid:" + tpdbId;
        movie["tmdbId"] = tmdbId ?? 0;
        movie["tpdbId"] = tpdbId;
        movie["foreignId"] = foreignId;
        movie["titleSlug"] = tmdbId is { } number ? "tmdb:" + Spelled(number) : foreignId;
        return foreignId;
    }

    private static bool IsMovie(JsonObject row) => Text(row, "itemType") == "movie";

    // What Whisparr's webhook says of a movie. It has no foreign id, and names the credits without an id.
    private static void DescribeInWebhook(JsonObject movie, JsonNode described)
    {
        described.AsObject().Remove("stashId");
        described["itemType"] = "Movie";
        described["releaseDate"] = Text(movie, "releaseDate")![..10];
        described["overview"] = Text(movie, "overview");
        described["website"] = Text(movie, "website");
        described["tmdbId"] = Number(movie, "tmdbId");
        described["tpdbId"] = Text(movie, "tpdbId");
        described["studioTitle"] = "Example Studio";
        described["performers"] = new JsonArray("Example Performer");
    }
}
