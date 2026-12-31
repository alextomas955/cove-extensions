using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

public sealed class EntitySearchNameTests
{
    private const string Read = "GET studio/" + ExampleLibrary.Studio;

    // Whisparr resets what the body leaves out, also a member that a later build adds.
    [Theory]
    [InlineData(null, "Northern Films", "Northern Films")]
    [InlineData("Old Name", "  Ærø & 24/7  ", "Ærø & 24/7")]
    [InlineData("Old Name", null, "")]
    [InlineData("Old Name", "   ", "")]
    public async Task TheWholeStudioIsSentOnceWithOnlyItsSearchNameChanged(string? held, string? typed, string stored)
    {
        await using var host = await StartAsync(held);
        var row = host.Whisparr.Studios[0];
        row["afterDate"] = "2026-01-02";
        row["tags"] = new JsonArray(3);
        row["aMemberOfALaterBuild"] = new JsonObject { ["kept"] = true };
        var expected = row.DeepClone().AsObject();
        expected["searchTitle"] = stored.Length == 0 ? null : stored;

        var changed = await ChangeAsync(host, typed);

        Assert.Equal(RefusalKind.None, changed.Refusal.Kind);
        var write = Assert.Single(host.Whisparr.Writes);
        Assert.Equal($"PUT studio/{row["id"]}", write.ToString());
        Assert.True(JsonNode.DeepEquals(expected, write.Json), write.Body);
        Assert.Equal(stored, (await host.ReadEntityAsync()).SearchName);
    }

    [Theory]
    [InlineData("Northern Films", " Northern Films ")]
    [InlineData(null, "")]
    [InlineData("", null)]
    public async Task ANameWhisparrAlreadyHasIsNotSent(string? held, string? typed)
    {
        await using var host = await StartAsync(held);

        var changed = await ChangeAsync(host, typed);

        Assert.Equal(RefusalKind.None, changed.Refusal.Kind);
        Assert.Empty(host.Whisparr.Writes);
    }

    [Theory]
    [InlineData("not held", RefusalKind.InstanceHoldsNoSuchEntity, 0)]
    [InlineData("not readable before the write", RefusalKind.InstanceRefused, 0)]
    [InlineData("lost before the write", RefusalKind.DidNotReachWhisparr, 0)]
    [InlineData("root folder gone", RefusalKind.InstanceRefused, 1)]
    [InlineData("answer lost", RefusalKind.DidNotReachWhisparr, 1)]
    [InlineData("written over", RefusalKind.InstanceDidNotReportTheChange, 1)]
    [InlineData("not read back", RefusalKind.InstanceDidNotReportTheChange, 1)]
    public async Task ANameThatIsNotKnownToHaveChangedSaysWhy(string failure, RefusalKind refusal, int writes)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: failure != "not held");
        if (failure == "root folder gone")
        {
            host.Whisparr.Studios[0]["rootFolderPath"] = "/gone";
        }

        var reads = 0;
        host.Whisparr.Answering = sent =>
        {
            reads += sent.ToString() == Read ? 1 : 0;
            return (failure, sent.Method.Method, reads) switch
            {
                ("not readable before the write", "GET", 2) => WhisparrDouble.Json(HttpStatusCode.OK, "[]"),
                ("lost before the write", "GET", >= 2) => WhisparrDouble.Lost(),
                ("answer lost", "PUT", _) => WhisparrDouble.Lost(),
                ("written over", "PUT", _) => WhisparrDouble.Json(HttpStatusCode.Accepted, "{}"),
                ("not read back", "GET", 3) => WhisparrDouble.Json(HttpStatusCode.OK, "[]"),
                _ => null,
            };
        };

        var changed = await ChangeAsync(host, "Northern Films");

        Assert.Equal(refusal, changed.Refusal.Kind);
        Assert.Equal(writes, host.Whisparr.Writes.Count);
    }

    // The write of the name sends the whole studio as it was read, so a change in between would be undone.
    [Theory]
    [InlineData("unmonitor", "{}")]
    [InlineData("monitor", """{"scope":"futureScenes"}""")]
    [InlineData("quality-profile", """{"qualityProfileId":PROFILE}""")]
    public async Task AChangeOfTheSameStudioWaitsForTheNameAndIsNotUndone(string change, string body)
    {
        await using var host = await StartAsync("Old Name");
        var profile = host.Whisparr.HoldsQualityProfile("Ultra-HD")["id"]!.GetValue<int>();
        var sent = JsonNode.Parse(body.Replace("PROFILE", $"{profile}", StringComparison.Ordinal));
        Task<JsonObject>? other = null;
        host.Whisparr.Arriving = async request =>
        {
            if (request.Method == HttpMethod.Put && other is null)
            {
                other = host.PostAsync<JsonObject>($"entity/studio/1/{change}", sent);
                await Task.WhenAny(other, Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
            }
        };

        Assert.Equal(RefusalKind.None, (await ChangeAsync(host, "Northern Films")).Refusal.Kind);
        Assert.Equal("none", WhisparrSyncHost.RefusalKindIn(await other!));

        var view = await host.ReadEntityAsync();
        Assert.Equal("Northern Films", view.SearchName);
        Assert.True(change switch
        {
            "unmonitor" => !view.Monitored,
            "monitor" => view.Scope is MonitorScope.FutureScenes,
            _ => view.QualityProfileId == profile,
        });
    }

    // A body without the name would otherwise remove the one the studio has.
    [Theory]
    [InlineData("performer", """{"searchName":"Northern Films"}""")]
    [InlineData("studio", "{}")]
    [InlineData("studio", """{"searchName":"Northern\nFilms"}""")]
    [InlineData("studio", """{"searchName":"- & -"}""")]
    [InlineData("studio", null)]
    public async Task ANameWhisparrCannotSearchForIsABadRequest(string kind, string? body)
    {
        await using var host = await StartAsync("Old Name");
        var sent = body is null
            ? new JsonObject { ["searchName"] = new string('a', 201) }
            : JsonNode.Parse(body);

        using var answered = await host.PostRawAsync($"entity/{kind}/1/search-name", sent);

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Whisparr.Requests);
    }

    private static async Task<WhisparrSyncHost> StartAsync(string? held)
    {
        var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        if (held is not null)
        {
            host.Whisparr.Studios[0]["searchTitle"] = held;
        }

        return host;
    }

    private static Task<SearchNameChangeResult> ChangeAsync(WhisparrSyncHost host, string? typed)
        => host.PostAsync<SearchNameChangeResult>("entity/studio/1/search-name", new { searchName = typed });
}
