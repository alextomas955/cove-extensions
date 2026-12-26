using System.Net;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Adding;

// The quality profiles the settings page offers for an add.
public sealed class QualityProfileRouteTests
{
    // Whisparr describes each profile at length, and the page needs its id and name. A profile stored with
    // an id below one can never download anything, so such a row is no choice.
    [Fact]
    public async Task TheProfilesAreOfferedInWhisparrsOrderWithTheOneAnAddTakesWhereNothingIsChosen()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "qualityprofile")
            ? WhisparrDouble.Json(
                HttpStatusCode.OK,
                """
                [{"id":4,"name":"Any","upgradeAllowed":true,"items":[{"quality":{"id":1}}]},
                 {"id":1,"name":"HD-1080p"},{"id":0,"name":"None"}]
                """)
            : null;

        var offered = await host.Http.GetStringAsync(
            host.Route("adding/quality-profiles"), TestContext.Current.CancellationToken);

        Assert.Equal(
            """{"address":"http://whisparr:6969","qualityProfiles":[{"id":4,"name":"Any"},{"id":1,"name":"HD-1080p"}],"defaultQualityProfileId":4}""",
            offered);
    }

    [Fact]
    public async Task AnInstanceWithNoProfileOffersNoneAndNoDefault()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.QualityProfiles.Clear();

        var offered = await ReadAsync(host);

        Assert.Empty(offered.QualityProfiles!);
        Assert.Null(offered.DefaultQualityProfileId);
    }

    // Not the same answer as an instance that has none.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ProfilesThatWereNotReadAreNeitherOfferedNorCalledEmpty(bool lost)
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.Answering = sent => (sent.Is(HttpMethod.Get, "qualityprofile"), lost) switch
        {
            (true, true) => WhisparrDouble.Lost(),
            (true, false) => WhisparrDouble.Json(HttpStatusCode.InternalServerError, "[]"),
            _ => null,
        };

        Assert.Equal(new QualityProfilesView(WhisparrDouble.Address, null, null), await ReadAsync(host));
        Assert.Equal(lost ? 1 : 0, host.Log.Lines.Count(line => line.Level == LogLevel.Warning));
    }

    [Fact]
    public async Task WithNoConnectionNothingIsOfferedAndNothingIsSent()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);

        Assert.Equal(new QualityProfilesView(null, null, null), await ReadAsync(host));
        Assert.Empty(host.Whisparr.Requests);
    }

    private static Task<QualityProfilesView> ReadAsync(WhisparrSyncHost host)
        => host.GetAsync<QualityProfilesView>("adding/quality-profiles");
}
