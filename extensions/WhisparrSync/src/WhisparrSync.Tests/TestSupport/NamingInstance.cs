using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>
/// An instance that holds its naming and media management resources and replaces the whole of one on
/// a write.
/// </summary>
internal sealed class NamingInstance
{
    public NamingInstance(bool scenes = false)
    {
        Naming = Assert.IsType<JsonObject>(
            JsonNode.Parse(ProbeFixtures.Read("whisparr-v5-5.0.0.320-naming.json")));
        Person(movies: false, scenes);
        MediaManagement = new JsonObject
        {
            ["id"] = 1,
            ["recycleBin"] = "/config/recycle",
            ["copyUsingHardlinks"] = true,
            ["autoRenameFolders"] = false,
        };
        Handler = BodyRecordingHandler.AnsweringEach(Answer);
    }

    public JsonObject Naming { get; private set; }

    public JsonObject MediaManagement { get; private set; }

    public BodyRecordingHandler Handler { get; }

    public WhisparrClientSource Source
        => TestWhisparrClient.SourceOver(new HttpClient(Handler), Handler);

    public WhisparrAccess Access(OptionsStore options, CredentialPort credentials)
        => new(
            options,
            credentials,
            Source,
            new MetadataSourcePort(NullLogger<MetadataSourcePort>.Instance),
            SetupHolds.HoldingNothing(),
            NullLogger.Instance);

    public RenamingFlags Flags => RenamingFlags.In(Naming.ToJsonString())!.Value;

    /// <summary>Changes the two settings as a person does on Whisparr's own page.</summary>
    public void Person(bool movies, bool scenes)
    {
        Naming["renameMovies"] = movies;
        Naming["renameScenes"] = scenes;
    }

    private (HttpStatusCode Status, string Answer) Answer(HttpMethod method, string path)
    {
        var naming = path == "/api/v5/config/naming";
        if (!naming && path != "/api/v5/config/mediamanagement")
        {
            // What else the setup check reads.
            Assert.Equal(HttpMethod.Get, method);
            return (HttpStatusCode.NotFound, "");
        }

        if (method == HttpMethod.Get)
        {
            return (HttpStatusCode.OK, (naming ? Naming : MediaManagement).ToJsonString());
        }

        var sent = Assert.IsType<JsonObject>(JsonNode.Parse(Handler.Requests[^1].Body));
        if (naming)
        {
            Naming = sent;
        }
        else
        {
            MediaManagement = sent;
        }

        return (HttpStatusCode.Accepted, sent.ToJsonString());
    }
}
