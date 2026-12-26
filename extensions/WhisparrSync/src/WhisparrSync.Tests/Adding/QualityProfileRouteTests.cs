using System.Net;
using System.Net.Http.Json;
using Cove.Core.Auth;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Adding;

public sealed class QualityProfileRouteTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheProfilesAreAnsweredInWhisparrsOrderWithTheOneAnAddTakesWhereNothingIsChosen()
    {
        await using var host = await HostAsync(200, MonitorHost.UnsortedProfiles);

        var read = await ReadAsync(host);

        Assert.Equal(MonitorHost.StoredAddress, read.Address);
        Assert.Equal(
            [new QualityProfileChoice(4, "Any"), new QualityProfileChoice(1, "HD-1080p")], read.QualityProfiles);
        Assert.Equal(4, read.DefaultQualityProfileId);
    }

    [Fact]
    public async Task TheAnswerCarriesNoOtherMemberOfWhisparrsRows()
    {
        await using var host = await HostAsync(
            200, """[{"id":4,"name":"Any","upgradeAllowed":true,"items":[{"quality":{"id":1}}]}]""");

        var body = await (await GetAsync(host)).Content.ReadAsStringAsync(TestCt);

        Assert.Equal(
            """{"address":"http://whisparr:6969","qualityProfiles":[{"id":4,"name":"Any"}],"defaultQualityProfileId":4}""",
            body);
    }

    [Fact]
    public async Task AnInstanceHoldingNoProfileAnswersAnEmptyListAndNoDefault()
    {
        await using var host = await HostAsync(200, "[]");

        var read = await ReadAsync(host);

        Assert.Empty(read.QualityProfiles!);
        Assert.Null(read.DefaultQualityProfileId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AListThatWasNotReadIsNotAnEmptyOne(bool notAnswered)
    {
        await using var host = await HostAsync(500, "[]");
        if (notAnswered)
        {
            host.Client.Unreachable.Add(nameof(IWhisparrClient.ReadQualityProfilesAsync));
        }

        var read = await ReadAsync(host);

        Assert.Equal(new QualityProfilesView(MonitorHost.StoredAddress, null, null), read);
        Assert.Equal(notAnswered ? 1 : 0, host.Log.Entries.Count(entry => entry.Level == LogLevel.Warning));
    }

    [Fact]
    public async Task WithNoConnectionNothingIsSent()
    {
        await using var host = await MonitorHost.CreateAsync(apiKey: null);

        var read = await ReadAsync(host);

        Assert.Equal(new QualityProfilesView(null, null, null), read);
        Assert.Empty(host.Client.Verbs);
    }

    [Fact]
    public async Task ACallerWithoutTheConfigureTierIsRefusedAndNothingIsSent()
    {
        await using var host = await MonitorHost.CreateAsync(
            principal: FakePrincipalAccessor.WithPermissions(Permissions.VideosRead));

        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(host)).StatusCode);
        Assert.Empty(host.Client.Verbs);
    }

    private static async Task<MonitorHost> HostAsync(int status, string profiles)
    {
        var host = await MonitorHost.CreateAsync();
        host.Client.Answering(
            nameof(IWhisparrClient.ReadQualityProfilesAsync), RecordingWhisparrClient.Json(status, profiles));
        return host;
    }

    private static Task<HttpResponseMessage> GetAsync(MonitorHost host)
        => host.Http.GetAsync($"/api/extensions/{host.ExtensionId}/adding/quality-profiles", TestCt);

    private static async Task<QualityProfilesView> ReadAsync(MonitorHost host)
    {
        var answered = await GetAsync(host);
        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<QualityProfilesView>(TestCt))!;
    }
}
