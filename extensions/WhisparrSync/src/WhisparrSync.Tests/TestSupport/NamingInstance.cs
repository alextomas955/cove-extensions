using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Connection;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>An instance that holds its naming resource and replaces the whole of it on a write.</summary>
internal sealed class NamingInstance
{
    // A member no release this product knows declares, beside the resource an instance answered with.
    private const string UnknownMember = "laterFormat";

    public NamingInstance(bool movies = false, bool scenes = false)
    {
        Naming = Assert.IsType<JsonObject>(
            JsonNode.Parse(ProbeFixtures.Read("whisparr-v5-5.0.0.320-naming.json")));
        Naming[UnknownMember] = new JsonObject { ["kept"] = "{Scene Title}" };
        Person(movies, scenes);
        Handler = BodyRecordingHandler.AnsweringEachAndStoppingPartWayOn(
            Answer, (method, _) => StopsAnsweringTheWrite && method == HttpMethod.Put);
    }

    public JsonObject Naming { get; private set; }

    public BodyRecordingHandler Handler { get; }

    /// <summary>Answers a write as an instance whose stored formats no longer validate.</summary>
    public bool RefusesTheWrite { get; set; }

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
        if (path != "/api/v5/config/naming")
        {
            // What else the setup check reads. Only the folder setting is held here.
            Assert.Equal(HttpMethod.Get, method);
            return path == "/api/v5/config/mediamanagement"
                ? (HttpStatusCode.OK, """{"autoRenameFolders":false}""")
                : (HttpStatusCode.NotFound, "");
        }

        WhileAnswering();
        if (method == HttpMethod.Get)
        {
            return (HttpStatusCode.OK, Naming.ToJsonString());
        }

        if (RefusesTheWrite)
        {
            return (HttpStatusCode.BadRequest, """[{"propertyName":"StandardSceneFormat"}]""");
        }

        Naming = Assert.IsType<JsonObject>(JsonNode.Parse(Handler.Requests[^1].Body));
        return FailsAfterTheWrite
            ? (HttpStatusCode.BadGateway, "")
            : (HttpStatusCode.Accepted, Naming.ToJsonString());
    }
}
