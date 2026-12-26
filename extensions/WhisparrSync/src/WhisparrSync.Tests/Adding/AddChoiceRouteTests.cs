using System.Net;
using System.Net.Http.Json;
using Cove.Core.Auth;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Adding;

public sealed class AddChoiceRouteTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

    [Fact]
    public async Task BothListsAreAnsweredInWhisparrsOrderWithTheOneAnAddTakesWhereNothingIsChosen()
    {
        await using var host = await MonitorHost.CreateAsync();
        Answering(
            host,
            MonitorHost.UnsortedProfiles,
            """
            [{"id":3,"path":"/films/","accessible":true,"freeSpace":1200,"unmappedFolders":[]},
             {"id":1,"path":"/archive","accessible":false}]
            """);

        var read = await ReadAsync(host);

        Assert.Equal(MonitorHost.StoredAddress, read.Address);
        Assert.Equal(
            [new QualityProfileChoice(4, "Any"), new QualityProfileChoice(1, "HD-1080p")], read.QualityProfiles);
        Assert.Equal(4, read.DefaultQualityProfileId);
        Assert.Equal(
            [new RootFolderChoice("/films/", true, 1200), new RootFolderChoice("/archive", false, null)],
            read.RootFolders);
        Assert.Equal("/films/", read.DefaultRootFolder);
    }

    // importFiles lists the files in the import folder, so it has no limit.
    [Fact]
    public async Task TheAnswerCarriesNoOtherMemberOfWhisparrsRows()
    {
        await using var host = await MonitorHost.CreateAsync();
        Answering(
            host,
            """[{"id":4,"name":"Any","upgradeAllowed":true,"items":[{"quality":{"id":1}}]}]""",
            """
            [{"id":3,"path":"/films","accessible":true,"freeSpace":1200,"importFiles":
              [{"id":9,"rootFolderId":3,"path":"/films/import/a.mp4","relativePath":"a.mp4","name":"a"}]}]
            """);

        var body = await (await GetAsync(host)).Content.ReadAsStringAsync(TestCt);

        Assert.Equal(
            """{"address":"http://whisparr:6969","qualityProfiles":[{"id":4,"name":"Any"}],"defaultQualityProfileId":4,"rootFolders":[{"path":"/films","accessible":true,"freeSpace":1200}],"defaultRootFolder":"/films"}""",
            body);
    }

    [Fact]
    public async Task AnInstanceHoldingNeitherAnswersTwoEmptyListsAndNoDefault()
    {
        await using var host = await MonitorHost.CreateAsync();
        Answering(host, "[]", "[]");

        var read = await ReadAsync(host);

        Assert.Empty(read.QualityProfiles!);
        Assert.Empty(read.RootFolders!);
        Assert.Null(read.DefaultQualityProfileId);
        Assert.Null(read.DefaultRootFolder);
    }

    [Theory]
    [InlineData(nameof(IWhisparrClient.ReadQualityProfilesAsync), true)]
    [InlineData(nameof(IWhisparrClient.ReadQualityProfilesAsync), false)]
    [InlineData(nameof(IWhisparrClient.ReadRootFoldersAsync), true)]
    [InlineData(nameof(IWhisparrClient.ReadRootFoldersAsync), false)]
    public async Task AListThatWasNotReadLeavesTheOtherOneAnswered(string verb, bool notAnswered)
    {
        await using var host = await MonitorHost.CreateAsync();
        if (notAnswered)
        {
            host.Client.Unreachable.Add(verb);
        }
        else
        {
            host.Client.Answering(verb, RecordingWhisparrClient.Json(500, "[]"));
        }

        var read = await ReadAsync(host);

        var profilesFailed = verb == nameof(IWhisparrClient.ReadQualityProfilesAsync);
        Assert.Equal(profilesFailed, read.QualityProfiles is null);
        Assert.Equal(profilesFailed, read.DefaultQualityProfileId is null);
        Assert.Equal(!profilesFailed, read.RootFolders is null);
        Assert.Equal(!profilesFailed, read.DefaultRootFolder is null);
        Assert.Equal(notAnswered ? 1 : 0, host.Log.Entries.Count(entry => entry.Level == LogLevel.Warning));
    }

    [Fact]
    public async Task WithNoConnectionNeitherListIsReadAndNothingIsSent()
    {
        await using var host = await MonitorHost.CreateAsync(apiKey: null);

        var read = await ReadAsync(host);

        Assert.Equal(new AddChoicesView(null, null, null, null, null), read);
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

    private static void Answering(MonitorHost host, string profiles, string rootFolders)
        => host.Client
            .Answering(
                nameof(IWhisparrClient.ReadQualityProfilesAsync), RecordingWhisparrClient.Json(200, profiles))
            .Answering(
                nameof(IWhisparrClient.ReadRootFoldersAsync), RecordingWhisparrClient.Json(200, rootFolders));

    private static Task<HttpResponseMessage> GetAsync(MonitorHost host)
        => host.Http.GetAsync($"/api/extensions/{host.ExtensionId}/adding/choices", TestCt);

    private static async Task<AddChoicesView> ReadAsync(MonitorHost host)
    {
        var answered = await GetAsync(host);
        answered.EnsureSuccessStatusCode();
        return (await answered.Content.ReadFromJsonAsync<AddChoicesView>(TestCt))!;
    }
}
