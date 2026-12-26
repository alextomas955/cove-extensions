using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Whisparr;

public sealed class WhisparrTargetsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // A key sent to another instance gives that instance the key.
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

    // Every page a person opens asks on load. While the held setup reading says Whisparr is unreachable,
    // each read answers the refusal its route gives an instance it could not reach, and sends nothing.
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

        var view = below.StartsWith("library/", StringComparison.Ordinal)
            ? await host.PostAsync<JsonObject>(below, new { coveIds = new[] { 1 } })
            : await host.GetAsync<JsonObject>(below);

        Assert.Equal(expected, view[member]?.GetValue<string>());
        Assert.Empty(host.Whisparr.Requests);
    }

    private static IEnumerable<LogLevel> LevelsOfLostReads(WhisparrSyncHost host)
        => host.Log.Lines
            .Where(line => line.Message.Contains("about its metadata source", StringComparison.Ordinal))
            .Select(line => line.Level);
}
