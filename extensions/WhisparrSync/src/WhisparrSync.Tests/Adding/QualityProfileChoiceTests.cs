using System.Net;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Adding;

// The quality profiles the settings page offers for an add.
public sealed class QualityProfileChoiceTests
{
    // A profile stored with an id below one can never download anything, so such a row is no choice.
    [Fact]
    public async Task TheProfilesAreOfferedInWhisparrsOrderWithTheOneAnAddTakesWhereNothingIsChosen()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "qualityprofile")
            ? WhisparrDouble.Json(
                HttpStatusCode.OK, """[{"id":4,"name":"Any"},{"id":1,"name":"HD-1080p"},{"id":0,"name":"None"}]""")
            : null;

        var offered = await host.GetAsync<AddChoicesView>("adding/choices");

        Assert.Equal(WhisparrDouble.Address, offered.Address);
        Assert.Equal(
            [new QualityProfileChoice(4, "Any"), new QualityProfileChoice(1, "HD-1080p")], offered.QualityProfiles);
        Assert.Equal(4, offered.DefaultQualityProfileId);
    }

    [Fact]
    public async Task AnInstanceWithNoProfileOffersNoneAndNoDefault()
    {
        await using var host = await WhisparrSyncHost.StartAsync();
        host.Whisparr.QualityProfiles.Clear();

        var offered = await host.GetAsync<AddChoicesView>("adding/choices");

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
            (true, true) => throw new HttpRequestException("The connection was lost."),
            (true, false) => new HttpResponseMessage(HttpStatusCode.InternalServerError),
            _ => null,
        };

        var offered = await host.GetAsync<AddChoicesView>("adding/choices");

        Assert.Null(offered.QualityProfiles);
        Assert.Null(offered.DefaultQualityProfileId);
        Assert.Equal(WhisparrDouble.Address, offered.Address);
    }

    [Fact]
    public async Task WithNoConnectionNothingIsOfferedAndNothingIsSent()
    {
        await using var host = await WhisparrSyncHost.StartAsync(connected: false);

        Assert.Equal(
            new AddChoicesView(null, null, null, null, null), await host.GetAsync<AddChoicesView>("adding/choices"));
        Assert.Empty(host.Whisparr.Requests);
    }
}
