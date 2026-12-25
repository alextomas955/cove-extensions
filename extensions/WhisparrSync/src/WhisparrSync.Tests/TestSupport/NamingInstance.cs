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
    // A member no release this product knows declares, beside the resource an instance answered with.
    private const string UnknownMember = "laterFormat";

    public NamingInstance(bool movies = false, bool scenes = false, bool folders = false)
    {
        Naming = Assert.IsType<JsonObject>(
            JsonNode.Parse(ProbeFixtures.Read("whisparr-v5-5.0.0.320-naming.json")));
        Naming[UnknownMember] = new JsonObject { ["kept"] = "{Scene Title}" };
        Person(movies, scenes);
        MediaManagement = new JsonObject
        {
            ["id"] = 1,
            ["recycleBin"] = "/config/recycle",
            ["copyUsingHardlinks"] = true,
            ["autoRenameFolders"] = folders,
            [UnknownMember] = "kept",
        };
        Handler = BodyRecordingHandler.AnsweringEachAndStoppingPartWayOn(
            Answer, (method, _) => StopsAnsweringTheWrite && method == HttpMethod.Put);
    }

    public JsonObject Naming { get; private set; }

    public JsonObject MediaManagement { get; private set; }

    public bool FoldersOn => MediaManagement["autoRenameFolders"]!.GetValue<bool>();

    public BodyRecordingHandler Handler { get; }

    /// <summary>Answers a write as an instance whose stored formats no longer validate.</summary>
    public bool RefusesTheWrite
    {
        get => RefusesNaming && RefusesMediaManagement;
        set => RefusesNaming = RefusesMediaManagement = value;
    }

    public bool RefusesNaming { get; set; }

    public bool RefusesMediaManagement { get; set; }

    /// <summary>Takes a write and drops the connection inside the answer.</summary>
    public bool StopsAnsweringTheWrite { get; set; }

    /// <summary>Takes a write, and a proxy in front of the instance answers 502 for it.</summary>
    public bool FailsAfterTheWrite { get; set; }

    /// <summary>What happens elsewhere in Cove while the instance answers a request.</summary>
    public Action WhileAnswering { get; set; } = () => { };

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

    public IReadOnlyList<JsonObject> Writes =>
    [
        .. Handler.Requests
            .Where(request => request.Method == HttpMethod.Put)
            .Select(request => Assert.IsType<JsonObject>(JsonNode.Parse(request.Body))),
    ];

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

        WhileAnswering();
        if (method == HttpMethod.Get)
        {
            return (HttpStatusCode.OK, (naming ? Naming : MediaManagement).ToJsonString());
        }

        if (naming ? RefusesNaming : RefusesMediaManagement)
        {
            return (HttpStatusCode.BadRequest, """[{"propertyName":"StandardSceneFormat"}]""");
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

        return FailsAfterTheWrite
            ? (HttpStatusCode.BadGateway, "")
            : (HttpStatusCode.Accepted, sent.ToJsonString());
    }
}
