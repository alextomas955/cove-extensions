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

    // A Whisparr from before the scene lookup can answer it with another scene, so nothing is asked but the
    // version, also before the first setup check read it.
    [Theory]
    [InlineData("entity/studio/1/missing", "refusal", "noInstanceConnected")]
    [InlineData("entity/studio/1/missing/count", "count", null)]
    [InlineData("scene/1", "refusal", "notConfigured")]
    [InlineData("library/studio/status", "refusal", "noInstanceConnected")]
    [InlineData("library/video/status", "refusal", "noInstanceConnected")]
    public async Task AWhisparrThatIsTooOldReadsAsNotConnectedUntilItIsUpdated(
        string below, string member, string? expected)
    {
        await using var host = await ExampleLibrary.StartAsync(held: true);
        host.Whisparr.SystemStatus["version"] = WhisparrDouble.TooOldVersion;
        host.Whisparr.Forget();

        var first = await ReadPageAsync(host, below);
        Assert.All(host.Whisparr.Requests, sent => Assert.True(sent.Is(HttpMethod.Get, "system/status")));
        await host.PostAsync<SetupCheckView>("setup/check");
        host.Whisparr.Forget();
        var checkedBefore = await ReadPageAsync(host, below);

        Assert.Empty(host.Whisparr.Requests);
        Assert.Equal(expected, first[member]?.GetValue<string>());
        Assert.Equal(expected, checkedBefore[member]?.GetValue<string>());

        host.Whisparr.SystemStatus["version"] = WhisparrDouble.SupportedVersion;
        await host.PostAsync<SetupCheckView>("setup/check");
        var updated = await ReadPageAsync(host, below);
        Assert.NotEqual(first.ToJsonString(), updated.ToJsonString());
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
