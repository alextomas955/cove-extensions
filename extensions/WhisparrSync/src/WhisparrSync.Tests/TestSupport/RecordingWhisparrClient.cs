using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// A member taking at most an id and a body: the notification verbs and the reads that take no
// argument or only a command id.
public sealed record IdAndBodyCall(string Verb, Uri BaseAddress, int? Id, JsonNode? Body);

public sealed record HistoryCall(Uri BaseAddress, string ApiKey, int Page, int PageSize);

// Every argument a member can carry has a place here, so nothing a call site supplied is dropped on
// the way into the log. An argument the member in question does not take reads as null, which is a
// fact about that member rather than a gap.
public sealed record ActingCall(string Verb, Uri BaseAddress, string ApiKey)
{
    public WhisparrEntityKind? Kind { get; init; }

    public string? ForeignId { get; init; }

    public string? Title { get; init; }

    public int? EntityId { get; init; }

    public IReadOnlyList<int>? EntityIds { get; init; }

    public MonitorScope? Scope { get; init; }

    public bool? Monitored { get; init; }

    public AddDefaults? Defaults { get; init; }

    public string? Folder { get; init; }

    public string? EntityFolder { get; init; }

    public JsonNode? Body { get; init; }
}

// Every member takes the cancellation token its signature declares and records nothing from it.
#pragma warning disable IDE0060, S1172 // The member this stands in for takes it.

// Stands in for the one seam every outbound request leaves through, so a path that reaches no call
// here contacted the instance not at all. The arguments are recorded rather than a count: the
// question a refusal has to answer is what would have been sent. Every call is appended to one
// ordered log, so an assertion that a path issued nothing reads a list that could have held the call.
//
// A member answering a response refuses unless the case stated an answer for it: an answer nobody
// chose would let a path read a body no instance sends. The members answering a reduction read the
// sets below, where an empty set is the stated answer that the instance holds none of them.
internal sealed class RecordingWhisparrClient(WhisparrBinding? binding = null) : IWhisparrClient
{
    private const string JsonContentType = "application/json; charset=utf-8";

    // What a case that asserts on the recorded instance gets back. A recorded call names the binding
    // rather than arguments, because a bound member takes none.
    internal static WhisparrBinding AnyInstance { get; }
        = new(new Uri("http://whisparr.test:6969/"), "recorded-key");

    public WhisparrBinding Binding { get; } = binding ?? AnyInstance;

    // The remote id each per-scene status read asked for.
    public List<string> SceneStatuses { get; } = [];

    public List<IReadOnlyCollection<string>> ExclusionReads { get; } = [];

    // The scenes on the instance's exclusion list, each with its exclusion row's own id. Both the
    // batch read and the single lookup answer from this one list.
    public Dictionary<string, int> Excluded { get; } = new(StringComparer.Ordinal);

    // The scenes released before the date their studio or performer is monitored from.
    public HashSet<string> DateGated { get; } = new(StringComparer.Ordinal);

    /// <summary>The exclusion list answers as one that did not arrive whole.</summary>
    public bool ExclusionListDoesNotArrive { get; set; }

    public List<IReadOnlyCollection<string>> SceneBatchReads { get; } = [];

    // What the instance lists for each entity, which is what the missing surface is composed from.
    // An entity absent from this map is one the instance holds no entry for.
    public Dictionary<string, IReadOnlyList<WhisparrCatalogueScene>> EntityCatalogues { get; }
        = new(StringComparer.OrdinalIgnoreCase);

    // The entities whose list is past the size Cove reads at once.
    public HashSet<string> CataloguesTooLarge { get; } = new(StringComparer.OrdinalIgnoreCase);

    // The entities and scenes this instance holds, keyed as the answering row would spell them. An
    // identifier absent from these is one the batch answers no row for.
    public Dictionary<string, WhisparrHeldCard> HeldEntityCards { get; }
        = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Runs while a catalogue read is on its way, before it answers.</summary>
    public Action? OnEntityCatalogueRead { get; set; }

    /// <summary>Runs while a batch lookup of scenes is on its way, before it answers.</summary>
    public Action? OnSceneBatchRead { get; set; }

    public Dictionary<string, WhisparrHeldCard> HeldSceneCards { get; }
        = new(StringComparer.OrdinalIgnoreCase);

    public List<string> ExclusionLookups { get; } = [];

    // The queue, keyed by the instance's own scene id. A scene absent here is one the queue names no
    // stage for.
    public Dictionary<int, SceneDownload> Downloads { get; } = [];

    public List<IReadOnlyList<int>> DownloadReads { get; } = [];

    /// <summary>The exclusion lookup answers as one that did not arrive whole.</summary>
    public bool ExclusionLookupDoesNotArrive { get; set; }

    // The call is recorded first, so a case can state both that the request was made and that
    // nothing came back. It is the one answer a queued response cannot express: a status is an
    // answer, and this is the absence of one.
    public HashSet<string> Unreachable { get; } = new(StringComparer.Ordinal);

    // An instance that accepted the connection and answered nothing within the bound. The shipped
    // client raises TaskCanceledException for it, as HttpClient raises for its own timeout.
    public HashSet<string> TimingOut { get; } = new(StringComparer.Ordinal);

    // What the instance reads for every file a case hands it. Both are non-zero, because zero is
    // what it answers for a path it could read nothing off.
    private const int QualityRead = 7;

    private const int LanguageRead = 1;

    public List<IdAndBodyCall> IdAndBodyCalls { get; } = [];

    public List<HistoryCall> Histories { get; } = [];

    public List<ActingCall> Acting { get; } = [];

    // An assertion over this states which verbs a path used rather than which it avoided, so a verb
    // added to the seam and then called is a failure rather than an omission from a list.
    public List<string> Verbs { get; } = [];

    // The members a case reached without stating an answer. Each also throws where it is called, but
    // a caller containing that throw would otherwise hide it.
    public List<string> UnexpectedCalls { get; } = [];

    // A queue per verb, because a registration reads the list twice, once to find and once to read
    // back, and the two answers are the point. A verb whose queue runs dry keeps answering with its
    // last entry, so a test only has to state the answers that differ, and a paged walk longer than
    // the queue keeps reading the last page it was given.
    public Dictionary<string, Queue<WhisparrResponse>> Answers { get; } = [];

    // What the instance answers when asked to test a notification, keyed by the address the
    // notification names, because the candidates of one registration are tested together. A null
    // answer is an address the instance got no answer from within the bound.
    public Dictionary<string, WhisparrResponse?> NotificationTests { get; } = new(StringComparer.Ordinal);

    public const string LeavesNamesAlone = """{"renameMovies":false,"renameScenes":false}""";

    public const string ReadsStashDbLocked = """{"sceneMetadataSource":"stashDb","locked":true}""";

    public RecordingWhisparrClient Answering(string verb, params WhisparrResponse[] answers)
    {
        Answers[verb] = new Queue<WhisparrResponse>(answers);
        return this;
    }

    // What each catalogue-read check answers, in order, the last one repeating. A check no case
    // stated an answer for is refused like any other unanswered call.
    private Queue<bool?>? _catalogueReads;

    public RecordingWhisparrClient AnsweringCatalogueReads(params bool?[] pending)
    {
        _catalogueReads = new Queue<bool?>(pending);
        return this;
    }

    public Task<bool?> IsCatalogueReadPendingAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
    {
        Acting.Add(Call(nameof(IsCatalogueReadPendingAsync)) with { Kind = kind, EntityId = entityId });
        Verbs.Add(nameof(IsCatalogueReadPendingAsync));

        if (_catalogueReads is not { Count: > 0 } queued)
        {
            UnexpectedCalls.Add(nameof(IsCatalogueReadPendingAsync));
            throw new InvalidOperationException(
                "Unexpected Whisparr call: IsCatalogueReadPendingAsync. Configure its response explicitly.");
        }

        return Task.FromResult(queued.Count == 1 ? queued.Peek() : queued.Dequeue());
    }

    // An instance that holds every scene as one entry, recorded outside the folder a run builds for
    // it, and takes the move into that folder and the attach after it.
    public RecordingWhisparrClient AnsweringThatScenesAreHeldElsewhere()
        => Answering(
                nameof(IWhisparrClient.ReadSceneByRemoteIdAsync),
                Json(200, """[{"id":31,"monitored":true,"path":"/config/library/elsewhere"}]"""))
            .Answering(nameof(IWhisparrClient.MoveEntityFolderAsync), Json(202, """{"id":31}"""))
            .Answering(nameof(AttachOwnedFilesAsync), Json(200, "{}"))
            .AnsweringCatalogueReads(false);

    public RecordingWhisparrClient ReadingStashDb()
        => Answering(nameof(IWhisparrClient.ReadMetadataSourceAsync), Json(200, ReadsStashDbLocked));

    public RecordingWhisparrClient Listing(string foreignId, params string[] sceneIds)
        => Listing(foreignId, [.. sceneIds.Select(id => CatalogueScene(id))]);

    public RecordingWhisparrClient Listing(
        string foreignId, IReadOnlyList<WhisparrCatalogueScene> scenes)
    {
        EntityCatalogues[foreignId] = scenes;
        return this;
    }

    public static WhisparrCatalogueScene CatalogueScene(
        string id, bool monitored = false, string? date = null, int instanceSceneId = 0)
        => new(id, id, date, null, null, null, [], [], monitored, HasFile: false, instanceSceneId);

    public static WhisparrResponse Json(int status, string body)
        => new(status, JsonContentType, body);

    public static WhisparrResponse TooLargeToRead()
        => Json(200, string.Empty) with { Refusal = MonitorRefusalKind.AnswerTooLargeToRead };

    public Task<WhisparrResponse> ReadNotificationSchemaAsync(CancellationToken ct)
        => Record(nameof(ReadNotificationSchemaAsync), null, null);

    public Task<WhisparrResponse> ListNotificationsAsync(CancellationToken ct)
        => Record(nameof(ListNotificationsAsync), null, null);

    public Task<WhisparrResponse> ReadRootFoldersAsync(CancellationToken ct)
        => Record(nameof(ReadRootFoldersAsync), null, null);

    public Task<WhisparrResponse> ReadMetadataSourceAsync(CancellationToken ct)
        => Record(nameof(ReadMetadataSourceAsync), null, null);

    public Task<WhisparrResponse> ReadQualityProfilesAsync(CancellationToken ct)
        => Record(nameof(ReadQualityProfilesAsync), null, null);

    public Task<WhisparrResponse> ReadHistoryAsync(int page, int pageSize, CancellationToken ct)
    {
        Histories.Add(new HistoryCall(Binding.BaseAddress, Binding.ApiKey, page, pageSize));
        Verbs.Add(nameof(ReadHistoryAsync));
        return Task.FromResult(Answer(nameof(ReadHistoryAsync)));
    }

    public Task<WhisparrResponse> ReadCommandAsync(int commandId, CancellationToken ct)
        => Record(nameof(ReadCommandAsync), commandId, null);

    public Task<WhisparrResponse> CreateNotificationAsync(JsonNode body, CancellationToken ct)
        => Record(nameof(CreateNotificationAsync), null, body);

    public Task<WhisparrResponse> UpdateNotificationAsync(
        int id, JsonNode body, CancellationToken ct)
        => Record(nameof(UpdateNotificationAsync), id, body);

    public Task<WhisparrResponse> TestNotificationAsync(JsonNode body, CancellationToken ct)
    {
        const string verb = nameof(TestNotificationAsync);
        IdAndBodyCalls.Add(new IdAndBodyCall(verb, Binding.BaseAddress, null, body.DeepClone()));
        Verbs.Add(verb);

        var url = TestedUrlOf(body);
        if (url is null || !NotificationTests.TryGetValue(url, out var answer))
        {
            UnexpectedCalls.Add(verb);
            throw new InvalidOperationException(
                $"Unexpected Whisparr call: {verb} for '{url}'. Configure its response explicitly.");
        }

        return answer is null
            ? throw new TaskCanceledException(
                "The request outlived the bound on one attempt.", new TimeoutException())
            : Task.FromResult(answer);
    }

    public static string? TestedUrlOf(JsonNode body)
        => body["fields"]?.AsArray()
            .FirstOrDefault(field => field?["name"]?.GetValue<string>() == "url")?["value"]
            ?.GetValue<string>();

    public Task<WhisparrResponse> ReadStudioAsync(string foreignId, CancellationToken ct)
        => RecordActing(Call(nameof(ReadStudioAsync)) with
        {
            Kind = WhisparrEntityKind.Studio,
            ForeignId = foreignId,
        });

    public Task<WhisparrResponse> AddMonitoredStudioAsync(
        string foreignId, MonitorScope scope, AddDefaults defaults, CancellationToken ct)
        => RecordActing(Call(nameof(AddMonitoredStudioAsync)) with
        {
            Kind = WhisparrEntityKind.Studio,
            ForeignId = foreignId,
            Scope = scope,
            Defaults = defaults,
            Monitored = true,
        });

    public Task<WhisparrResponse> SetStudioMonitoredAsync(
        int entityId, bool monitored, CancellationToken ct)
        => RecordActing(Call(nameof(SetStudioMonitoredAsync)) with
        {
            Kind = WhisparrEntityKind.Studio,
            EntityId = entityId,
            Monitored = monitored,
        });

    public Task<WhisparrResponse> MonitorStudioAtAsync(
        int entityId, MonitorScope scope, CancellationToken ct)
        => RecordActing(Call(nameof(MonitorStudioAtAsync)) with
        {
            Kind = WhisparrEntityKind.Studio,
            EntityId = entityId,
            Scope = scope,
            Monitored = true,
        });

    public Task<WhisparrResponse> SetStudioScopeAsync(
        int entityId, MonitorScope scope, CancellationToken ct)
        => RecordActing(Call(nameof(SetStudioScopeAsync)) with
        {
            Kind = WhisparrEntityKind.Studio,
            EntityId = entityId,
            Scope = scope,
        });

    public Task<WhisparrResponse> ReadPerformerAsync(string foreignId, CancellationToken ct)
        => RecordActing(Call(nameof(ReadPerformerAsync)) with
        {
            Kind = WhisparrEntityKind.Performer,
            ForeignId = foreignId,
        });

    public Task<WhisparrResponse> AddMonitoredPerformerAsync(
        string foreignId, AddDefaults defaults, CancellationToken ct)
        => RecordActing(Call(nameof(AddMonitoredPerformerAsync)) with
        {
            Kind = WhisparrEntityKind.Performer,
            ForeignId = foreignId,
            Defaults = defaults,
            Monitored = true,
        });

    public Task<WhisparrResponse> SetPerformerMonitoredAsync(
        int entityId, bool monitored, CancellationToken ct)
        => RecordActing(Call(nameof(SetPerformerMonitoredAsync)) with
        {
            Kind = WhisparrEntityKind.Performer,
            EntityId = entityId,
            Monitored = monitored,
        });

    public Task<WhisparrResponse> SetSceneMonitoredAsync(
        int sceneId, bool monitored, CancellationToken ct)
        => RecordActing(Call(nameof(SetSceneMonitoredAsync)) with
        {
            EntityId = sceneId,
            Monitored = monitored,
        });

    public Task<WhisparrResponse> AddSceneExclusionAsync(
        string foreignId, string? title, CancellationToken ct)
        => RecordActing(
            Call(nameof(AddSceneExclusionAsync)) with { ForeignId = foreignId, Title = title });

    // The row then names a person's reason, as every later lookup answers.
    public Task<WhisparrResponse> TakeOverSceneExclusionAsync(
        int exclusionId, string foreignId, string? title, CancellationToken ct)
    {
        DateGated.Remove(foreignId);
        return RecordActing(Call(nameof(TakeOverSceneExclusionAsync)) with
        {
            EntityId = exclusionId,
            ForeignId = foreignId,
            Title = title,
        });
    }

    public Task<WhisparrResponse> RemoveSceneExclusionAsync(int exclusionId, CancellationToken ct)
        => RecordActing(Call(nameof(RemoveSceneExclusionAsync)) with { EntityId = exclusionId });

    public Task<WhisparrResponse> AddSceneAsync(
        string foreignId, bool monitored, AddDefaults defaults, CancellationToken ct)
    {
        var answered = RecordActing(Call(nameof(AddSceneAsync)) with
        {
            ForeignId = foreignId,
            Monitored = monitored,
            Defaults = defaults,
        });

        // The first add of a scene older than the gate is turned down and excluded, and an add for
        // an excluded scene is taken.
        return DateGated.Contains(foreignId) && Excluded.TryAdd(foreignId, 1)
            ? Task.FromResult(Json(409, "{}"))
            : answered;
    }

    public Task<WhisparrResponse> MoveEntityFolderAsync(
        int entityId, string rootFolderPath, string? entityFolderPath, CancellationToken ct)
        => RecordActing(Call(nameof(MoveEntityFolderAsync)) with
        {
            EntityId = entityId,
            Folder = rootFolderPath,
            EntityFolder = entityFolderPath,
        });

    public Task<WhisparrResponse> RefreshCatalogueAsync(
        WhisparrEntityKind kind, int entityId, CancellationToken ct)
        => RecordActing(Call(nameof(RefreshCatalogueAsync)) with
        {
            Kind = kind,
            EntityId = entityId,
        });

    public Task<WhisparrResponse> ReadMediaManagementAsync(CancellationToken ct)
        => RecordActing(Call(nameof(ReadMediaManagementAsync)));

    public Task<WhisparrResponse> ReadNamingSettingsAsync(CancellationToken ct)
        => RecordActing(Call(nameof(ReadNamingSettingsAsync)));

    public Task<WhisparrResponse> SetRenamingAsync(
        RenamingFlags members, bool enabled, CancellationToken ct)
        => RecordActing(Call(nameof(SetRenamingAsync)));

    public Task<WhisparrResponse> SetMediaManagementAsync(
        string member, bool enabled, CancellationToken ct)
        => RecordActing(Call(nameof(SetMediaManagementAsync)));

    public Task<WhisparrResponse> ReadHostSettingsAsync(CancellationToken ct)
        => RecordActing(Call(nameof(ReadHostSettingsAsync)));

    // The instance answers a reading with the row it was asked about, carrying the path it was
    // asked with. A canned body cannot carry a path a case never spells, so the row is composed
    // from the request and the quality alone is the case's to state.
    public Task<WhisparrResponse> ReadFileAsync(string path, CancellationToken ct)
    {
        Acting.Add(Call(nameof(ReadFileAsync)) with
        {
            Folder = path,
        });
        Verbs.Add(nameof(ReadFileAsync));

        if (Unreachable.Contains(nameof(ReadFileAsync)))
        {
            throw new HttpRequestException("nothing answered");
        }

        var rows = new JsonArray(new JsonObject
        {
            ["path"] = path,
            ["quality"] = new JsonObject { ["quality"] = new JsonObject { ["id"] = QualityRead } },
            ["languages"] = new JsonArray(new JsonObject { ["id"] = LanguageRead }),
        });

        return Task.FromResult(Json(200, rows.ToJsonString()));
    }

    public Task<WhisparrResponse> ReadRecordedFilesAsync(int entityId, CancellationToken ct)
        => RecordActing(Call(nameof(ReadRecordedFilesAsync)) with { EntityId = entityId });

    public Task<WhisparrResponse> AttachOwnedFilesAsync(JsonNode files, CancellationToken ct)
        => RecordActing(Call(nameof(AttachOwnedFilesAsync)) with { Body = files });

    public Task<WhisparrResponse> ReadInstanceFolderAsync(string directory, CancellationToken ct)
        => RecordActing(Call(nameof(ReadInstanceFolderAsync)) with { Folder = directory });

    public Task<WhisparrResponse> SearchMonitoredAsync(
        WhisparrEntityKind kind, IReadOnlyList<int> entityIds, CancellationToken ct)
        => RecordActing(Call(nameof(SearchMonitoredAsync)) with
        {
            Kind = kind,
            EntityIds = [.. entityIds],
        });

    public Task<WhisparrResponse> SearchScenesAsync(IReadOnlyList<int> sceneIds, CancellationToken ct)
        => RecordActing(Call(nameof(SearchScenesAsync)) with { EntityIds = [.. sceneIds] });

    public Task<WhisparrResponse> ReadSceneByRemoteIdAsync(string remoteId, CancellationToken ct)
    {
        SceneStatuses.Add(remoteId);
        Verbs.Add(nameof(ReadSceneByRemoteIdAsync));
        return Task.FromResult(Answer(nameof(ReadSceneByRemoteIdAsync)));
    }

    public Task<SceneExclusionReading> ReduceExclusionsAsync(
        IReadOnlyCollection<string> providerSceneIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(providerSceneIds);
        ExclusionReads.Add([.. providerSceneIds]);
        Verbs.Add(nameof(ReduceExclusionsAsync));
        return Task.FromResult(
            ExclusionListDoesNotArrive
                ? SceneExclusionReading.DidNotComplete
                : SceneExclusionReading.Naming(
                    providerSceneIds.Where(Excluded.ContainsKey).ToHashSet(StringComparer.Ordinal)));
    }

    public Task<IReadOnlyDictionary<string, WhisparrHeldCard>> ReadHeldEntitiesAsync(
        WhisparrEntityKind kind, IReadOnlyList<string> foreignIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(foreignIds);
        Verbs.Add(nameof(ReadHeldEntitiesAsync));
        ThrowIfUnreachable(nameof(ReadHeldEntitiesAsync));
        return Task.FromResult<IReadOnlyDictionary<string, WhisparrHeldCard>>(HeldAmong(foreignIds, HeldEntityCards));
    }

    public Task<IReadOnlyDictionary<string, WhisparrHeldCard>> ReadHeldSceneCardsAsync(
        IReadOnlyList<string> foreignIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(foreignIds);
        SceneBatchReads.Add([.. foreignIds]);
        Verbs.Add(nameof(ReadHeldSceneCardsAsync));
        ThrowIfUnreachable(nameof(ReadHeldSceneCardsAsync));
        OnSceneBatchRead?.Invoke();
        return Task.FromResult<IReadOnlyDictionary<string, WhisparrHeldCard>>(HeldAmong(foreignIds, HeldSceneCards));
    }

    public Task<IReadOnlyDictionary<int, SceneDownload>> ReadDownloadsAsync(
        IReadOnlyList<int> sceneIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sceneIds);
        DownloadReads.Add([.. sceneIds]);
        Verbs.Add(nameof(ReadDownloadsAsync));
        ThrowIfUnreachable(nameof(ReadDownloadsAsync));
        return Task.FromResult<IReadOnlyDictionary<int, SceneDownload>>(
            Downloads.Where(entry => sceneIds.Contains(entry.Key))
                .ToDictionary(entry => entry.Key, entry => entry.Value));
    }

    public Task<WhisparrResponse> ReadHealthAsync(CancellationToken ct)
        => Record(nameof(ReadHealthAsync), null, null);

    public Task<WhisparrResponse> ReadQueueStatusAsync(CancellationToken ct)
        => Record(nameof(ReadQueueStatusAsync), null, null);

    public Task<WhisparrResponse> TrackStudioCatalogueAsync(
        string foreignId, AddDefaults defaults, CancellationToken ct)
        => RecordActing(Call(nameof(TrackStudioCatalogueAsync)) with
        {
            Kind = WhisparrEntityKind.Studio,
            ForeignId = foreignId,
            Defaults = defaults,
        });

    public Task<WhisparrResponse> TrackHeldStudioAsync(int entityId, CancellationToken ct)
        => RecordActing(Call(nameof(TrackHeldStudioAsync)) with
        {
            Kind = WhisparrEntityKind.Studio,
            EntityId = entityId,
        });

    public Task<WhisparrResponse> ListPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct)
        => RecordActing(Call(nameof(ListPerformersAsync)) with
        {
            Kind = WhisparrEntityKind.Performer,
            EntityIds = [.. performerIds],
        });

    public Task<WhisparrResponse> RefreshPerformersAsync(IReadOnlyList<int> performerIds, CancellationToken ct)
        => RecordActing(Call(nameof(RefreshPerformersAsync)) with
        {
            Kind = WhisparrEntityKind.Performer,
            EntityIds = [.. performerIds],
        });

    public Task<WhisparrResponse> TrackHeldPerformerAsync(int entityId, CancellationToken ct)
        => RecordActing(Call(nameof(TrackHeldPerformerAsync)) with
        {
            Kind = WhisparrEntityKind.Performer,
            EntityId = entityId,
        });

    public Task<WhisparrResponse> TrackPerformerCatalogueAsync(
        string foreignId, AddDefaults defaults, CancellationToken ct)
        => RecordActing(Call(nameof(TrackPerformerCatalogueAsync)) with
        {
            Kind = WhisparrEntityKind.Performer,
            ForeignId = foreignId,
            Defaults = defaults,
        });

    public Task<WhisparrEntityCatalogue> ReadEntityCatalogueAsync(
        WhisparrEntityKind kind, string foreignId, CancellationToken ct)
    {
        Verbs.Add(nameof(ReadEntityCatalogueAsync));
        ThrowIfUnreachable(nameof(ReadEntityCatalogueAsync));
        OnEntityCatalogueRead?.Invoke();

        if (CataloguesTooLarge.Contains(foreignId))
        {
            return Task.FromResult(
                WhisparrEntityCatalogue.Refused(WhisparrCatalogueRefusal.TooLargeToRead));
        }

        return Task.FromResult(
            EntityCatalogues.TryGetValue(foreignId, out var scenes)
                ? WhisparrEntityCatalogue.Listing(scenes)
                : WhisparrEntityCatalogue.Refused(WhisparrCatalogueRefusal.EntityNotHeld));
    }

    public Task<SceneExclusionLookup> FindSceneExclusionAsync(string foreignId, CancellationToken ct)
    {
        ExclusionLookups.Add(foreignId);
        Verbs.Add(nameof(FindSceneExclusionAsync));

        if (ExclusionLookupDoesNotArrive)
        {
            return Task.FromResult(SceneExclusionLookup.DidNotComplete);
        }

        return Task.FromResult(
            Excluded.TryGetValue(foreignId, out var exclusionId)
                ? SceneExclusionLookup.At(exclusionId, DateGated.Contains(foreignId))
                : SceneExclusionLookup.NamesNoExclusion);
    }

    private ActingCall Call(string verb) => new(verb, Binding.BaseAddress, Binding.ApiKey);

    private Task<WhisparrResponse> Record(string verb, int? id, JsonNode? body)
    {
        IdAndBodyCalls.Add(new IdAndBodyCall(verb, Binding.BaseAddress, id, body?.DeepClone()));
        Verbs.Add(verb);
        return Task.FromResult(Answer(verb));
    }

    // Both lists are appended here and nowhere else, so the ordered verb log cannot disagree with the
    // arguments log about what happened. The body is cloned so a recorded body that aliased a mutable
    // node cannot answer for its own later state.
    private Task<WhisparrResponse> RecordActing(ActingCall call)
    {
        Acting.Add(call with { Body = call.Body?.DeepClone() });
        Verbs.Add(call.Verb);
        return Task.FromResult(Answer(call.Verb));
    }

    private static Dictionary<string, WhisparrHeldCard> HeldAmong(
        IReadOnlyList<string> asked, Dictionary<string, WhisparrHeldCard> held)
    {
        var found = new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal);
        foreach (var id in asked)
        {
            if (held.TryGetValue(id, out var card))
            {
                found[id] = card;
            }
        }

        return found;
    }

    private void ThrowIfUnreachable(string verb)
    {
        if (Unreachable.Contains(verb))
        {
            throw new HttpRequestException("nothing answered");
        }

        if (TimingOut.Contains(verb))
        {
            throw new TaskCanceledException(
                "The request outlived the bound on one attempt.", new TimeoutException());
        }
    }

    private WhisparrResponse Answer(string verb)
    {
        ThrowIfUnreachable(verb);

        if (!Answers.TryGetValue(verb, out var queued) || queued.Count == 0)
        {
            UnexpectedCalls.Add(verb);
            throw new InvalidOperationException(
                $"Unexpected Whisparr call: {verb}. Configure its response explicitly.");
        }

        return queued.Count == 1 ? queued.Peek() : queued.Dequeue();
    }
}

#pragma warning restore IDE0060, S1172
