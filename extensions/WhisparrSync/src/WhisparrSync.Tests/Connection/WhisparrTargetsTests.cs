using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Connection;

public sealed class WhisparrTargetsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A key sent to another Whisparr gives that one the key.
    [Fact]
    public async Task EachTargetTakesTheAddressAndTheKeyOfTheStoredRow()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        using var scope = host.CreateScope();
        var targets = scope.ServiceProvider.GetRequiredService<WhisparrTargets>();
        await targets.ResolveConnectedAsync(Ct);
        await using (var db = host.NewContext())
        {
            await db.Set<WhisparrCredentialEntity>().ExecuteUpdateAsync(
                row => row
                    .SetProperty(entity => entity.Address, "http://elsewhere:7000")
                    .SetProperty(entity => entity.ApiKey, "another-key"),
                Ct);
        }

        await targets.ResolveConnectedAsync(Ct);

        Assert.Equal(
            [("whisparr", WhisparrDouble.ApiKey), ("elsewhere", "another-key")],
            host.Whisparr.Requests.Select(sent => (sent.Address.Host, sent.ApiKey!)).Distinct());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://elsewhere:7000")]
    public async Task ARunStopsWhereItsChecksDidNotPassForTheStoredAddress(string? checkedAddress)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        using var scope = host.CreateScope();
        var targets = scope.ServiceProvider.GetRequiredService<WhisparrTargets>();

        await Assert.ThrowsAsync<ConnectionChangedException>(
            () => targets.ResolveForRunAsync(checkedAddress, Ct));

        Assert.Empty(host.Whisparr.Requests);
        Assert.NotNull(await targets.ResolveForRunAsync(WhisparrDouble.Address + "/", Ct));
    }

    [Fact]
    public async Task ThePrintedFormOfATargetDoesNotShowTheKey()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        using var scope = host.CreateScope();

        var target = await scope.ServiceProvider.GetRequiredService<WhisparrTargets>().ResolveConnectedAsync(Ct);

        Assert.Equal(WhisparrDouble.ApiKey, target!.Binding.ApiKey);
        Assert.DoesNotContain(WhisparrDouble.ApiKey, target.ToString(), StringComparison.Ordinal);
    }

    // A page asks several routes at once, and each reads the source before anything else.
    [Fact]
    public async Task ReadsOfTheSourceAtOnceThatGetNoAnswerWarnOnce()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        using var first = host.CreateScope();
        using var second = host.CreateScope();
        var arrived = 0;
        var both = new TaskCompletionSource();
        host.Whisparr.LosesTheConnectionOn(HttpMethod.Get, "config/metadatasource");
        host.Whisparr.Arriving = async _ =>
        {
            if (Interlocked.Increment(ref arrived) == 2)
            {
                both.SetResult();
            }

            await both.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        };

        await Task.WhenAll(new[] { first, second }.Select(
            scope => scope.ServiceProvider.GetRequiredService<WhisparrTargets>().ResolveConnectedAsync(Ct)));

        Assert.Equal([LogLevel.Debug, LogLevel.Warning], LevelsOfLostReads(host).Order());
    }

    [Fact]
    public async Task AWhisparrThatAnsweredAndIsDownAgainIsWarnedAboutAgain()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.MetadataSource["locked"] = false;
        using var scope = host.CreateScope();
        var targets = scope.ServiceProvider.GetRequiredService<WhisparrTargets>();

        foreach (var down in new[] { true, true, false, true })
        {
            host.Whisparr.Answering = _ => down ? WhisparrDouble.Lost() : null;
            await targets.ResolveConnectedAsync(Ct);
        }

        Assert.Equal([LogLevel.Warning, LogLevel.Debug, LogLevel.Warning], LevelsOfLostReads(host));
    }

    // Every page the user opens asks on load, and each request to a Whisparr that is down waits out
    // its time limit.
    [Theory]
    [InlineData("entity/studio/1/missing", "refusal", "whisparrCatalogueNotRead")]
    [InlineData("entity/studio/1/missing/count", "count", null)]
    [InlineData("scene/1", "refusal", "didNotReachWhisparr")]
    [InlineData("library/studio/status", "refusal", "instanceUnreachable")]
    public async Task AReadWhileTheHeldReadingSaysWhisparrIsUnreachableSendsNothing(
        string below, string member, string? expected)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.Unreachable = true;
        await host.GetAsync<SetupCheckView>("setup");
        host.Whisparr.Forget();

        var view = await ReadPageAsync(host, below);

        Assert.Equal(expected, view[member]?.GetValue<string>());
        Assert.Empty(host.Whisparr.Requests);
    }

    // A Whisparr from before the scene lookup can answer it with another scene, so no page may ask.
    [Theory]
    [InlineData("entity/studio/1/missing", "refusal")]
    [InlineData("entity/studio/1/missing/count", null)]
    [InlineData("entity/studio/1/monitoring", "refusal.kind")]
    [InlineData("scene/1", "refusal")]
    [InlineData("library/studio/status", "refusal")]
    [InlineData("library/video/status", "refusal")]
    public async Task APageOverAWhisparrThatIsTooOldSaysSoAndAsksOnlyForItsVersionAndItsSource(
        string below, string? member)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.SystemStatus["version"] = "5.0.0.581";
        await host.PostAsync<SetupCheckView>("setup/check");
        host.Whisparr.Forget();

        var view = await ReadPageAsync(host, below);

        if (member is not null)
        {
            var named = member.Split('.').Aggregate((JsonNode?)view, (node, part) => node![part]);
            Assert.Equal("whisparrTooOld", named!.GetValue<string>());
        }

        Assert.All(
            host.Whisparr.Requests,
            sent => Assert.Contains(sent.ToString(), new[] { "GET system/status", "GET config/metadatasource" }));
    }

    // Nothing in Cove changes when Whisparr is updated, so no saved setting can bring the page back.
    [Fact]
    public async Task APageWorksAgainAsSoonAsWhisparrIsUpdated()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.SystemStatus["version"] = "5.0.0.581";
        await host.PostAsync<SetupCheckView>("setup/check");
        Assert.Equal("whisparrTooOld", (await ReadPageAsync(host, "scene/1"))["refusal"]!.GetValue<string>());

        host.Whisparr.SystemStatus["version"] = WhisparrDouble.SupportedVersion;

        Assert.Equal("none", (await ReadPageAsync(host, "scene/1"))["refusal"]!.GetValue<string>());
    }

    [Fact]
    public async Task AnActionOnAWhisparrThatIsTooOldIsRefusedWithTheReason()
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.SystemStatus["version"] = "5.0.0.581";
        await host.PostAsync<SetupCheckView>("setup/check");
        host.Whisparr.Forget();

        var answered = await host.Http.PostAsync(host.Route("scene/1/search"), null, Ct);

        Assert.Equal(HttpStatusCode.Conflict, answered.StatusCode);
        var problem = await answered.Content.ReadFromJsonAsync<JsonObject>(Ct);
        Assert.Equal("WHISPARR_TOO_OLD", problem!["code"]!.GetValue<string>());
        Assert.Equal(
            "Nothing was changed. Whisparr is too old for Whisparr Sync. Update Whisparr to its newest develop version.",
            problem["detail"]!.GetValue<string>());
        Assert.Empty(host.Whisparr.Writes);
    }

    private static Task<JsonObject> ReadPageAsync(WhisparrSyncHost host, string below)
        => below.StartsWith("library/", StringComparison.Ordinal)
            ? host.PostAsync<JsonObject>(below, new { coveIds = new[] { 1 } })
            : host.GetAsync<JsonObject>(below);

    private static IEnumerable<LogLevel> LevelsOfLostReads(WhisparrSyncHost host)
        => host.Log.Lines
            .Where(line => line.Message.Contains("about its metadata source", StringComparison.Ordinal))
            .Select(line => line.Level);
}
