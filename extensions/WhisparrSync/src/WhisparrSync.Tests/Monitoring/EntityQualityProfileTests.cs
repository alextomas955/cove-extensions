using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

public sealed class EntityQualityProfileTests
{
    // Whisparr keeps each scene's own profile, and changes only what the body names.
    [Theory]
    [InlineData("studio")]
    [InlineData("performer")]
    public async Task TheProfileOfOneEntityChangesInOneWriteAndThePageReadsIt(string kind)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);
        var chosen = host.Whisparr.HoldsQualityProfile("Ultra-HD")["id"]!.GetValue<int>();
        var row = (kind == "studio" ? host.Whisparr.Studios : host.Whisparr.Performers)[0];
        var before = host.Whisparr.Scenes[0]["qualityProfileId"]!.GetValue<int>();

        var changed = await ChangeAsync(host, kind, chosen);

        Assert.Equal(RefusalKind.None, changed.Refusal.Kind);
        var write = Assert.Single(host.Whisparr.Writes);
        Assert.Equal(
            ($"PUT {kind}/editor", $$"""{"{{kind}}Ids":[{{row["id"]}}],"qualityProfileId":{{chosen}}}"""),
            (write.ToString(), write.Body));
        var view = await host.ReadEntityAsync(kind);
        Assert.Equal((chosen, true), (view.QualityProfileId, view.Monitored));
        Assert.Equal(before, host.Whisparr.Scenes[0]["qualityProfileId"]!.GetValue<int>());
    }

    [Theory]
    [InlineData("gone", RefusalKind.ChosenQualityProfileGone)]
    [InlineData("list lost", RefusalKind.DidNotReachWhisparr)]
    [InlineData("refused", RefusalKind.InstanceRefused)]
    [InlineData("not held", RefusalKind.InstanceHoldsNoSuchEntity)]
    [InlineData("written over", RefusalKind.InstanceDidNotReportTheChange)]
    public async Task AProfileThatDidNotChangeSaysWhy(string failure, RefusalKind refusal)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: failure != "not held");
        var chosen = host.Whisparr.HoldsQualityProfile("Ultra-HD")["id"]!.GetValue<int>();
        host.Whisparr.Answering = sent => (failure, sent.ToString()) switch
        {
            ("list lost", "GET qualityprofile") => WhisparrDouble.Lost(),
            ("refused", "PUT studio/editor") => WhisparrDouble.Error(),
            ("written over", "PUT studio/editor") => WhisparrDouble.Json(HttpStatusCode.Accepted, "[]"),
            _ => null,
        };

        var changed = await ChangeAsync(host, "studio", failure == "gone" ? chosen + 1 : chosen);

        Assert.Equal(refusal, changed.Refusal.Kind);
        Assert.Equal(failure is "refused" or "written over" ? 1 : 0, host.Whisparr.Writes.Count);
    }

    [Theory]
    [InlineData("entity/studio/1", 0)]
    [InlineData("scene/1", 0)]
    [InlineData("scene/0", 4)]
    public async Task ARequestThatNamesNothingIsABadRequest(string named, int profile)
    {
        await using var host = await WhisparrSyncHost.StartReadyAsync(held: true);

        using var answered = await host.PostRawAsync(
            named + "/quality-profile", new JsonObject { ["qualityProfileId"] = profile });

        Assert.Equal(HttpStatusCode.BadRequest, answered.StatusCode);
        Assert.Empty(host.Whisparr.Requests);
    }

    private static Task<QualityProfileChangeResult> ChangeAsync(WhisparrSyncHost host, string kind, int profile)
        => host.PostAsync<QualityProfileChangeResult>(
            $"entity/{kind}/1/quality-profile", new { qualityProfileId = profile });
}
