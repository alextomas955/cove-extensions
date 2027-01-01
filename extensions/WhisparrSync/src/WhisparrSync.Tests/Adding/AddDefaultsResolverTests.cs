using WhisparrSync.Adding;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Refusals;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Adding;

public sealed class AddDefaultsResolverTests
{
    private const string SortedProfiles = """[{"id":1,"name":"HD-1080p"},{"id":4,"name":"Any"}]""";

    private const string ZeroFirstProfile = """[{"id":0,"name":"Any"},{"id":4,"name":"HD-1080p"}]""";

    private const string UnsortedProfiles = """[{"id":4,"name":"Any"},{"id":1,"name":"HD-1080p"}]""";

    private const string OneRootFolder = """[{"id":1,"path":"/config/library","accessible":true}]""";

    private const string EmptyList = "[]";

    // The user reads one sentence, so it names the value the add needs first.
    [Fact]
    public void BothListsEmptyAnswersTheProfileStopBecauseAProfileIsTheEarlierOne()
    {
        var resolved = Offered(EmptyList, EmptyList);

        Assert.Equal(RefusalKind.NoQualityProfile, resolved.Refusal.Kind);
        Assert.Null(resolved.Value);
    }

    // The first as received is 4, the lowest id is 1, and the first by name is 1. So a sort
    // anywhere shows.
    [Fact]
    public void TheProfileTakenIsTheFirstOfferedAndNotTheLowestIdAndNotTheFirstByName()
    {
        var asReceived = Offered(UnsortedProfiles, OneRootFolder);

        Assert.Equal(RefusalKind.None, asReceived.Refusal.Kind);
        Assert.Equal(4, asReceived.Value?.QualityProfileId);

        // The other way round answers the other id, so the assertion above is about the order.
        var reversed = Offered(SortedProfiles, OneRootFolder);

        Assert.Equal(1, reversed.Value?.QualityProfileId);
    }

    // Whisparr accepts a zero profile id and echoes it back. An entity stored with it can never
    // download anything, so no answer from Whisparr shows the mistake.
    [Theory]
    [InlineData(EmptyList)]
    [InlineData(ZeroFirstProfile)]
    [InlineData("""[{"id":0,"name":"Any"}]""")]
    [InlineData("""[{"id":-1,"name":"Any"}]""")]
    [InlineData("""[{"name":"Any"}]""")]
    [InlineData("""[{"id":"4","name":"Any"}]""")]
    public void NoCompositionEverCarriesAProfileIdBelowOne(string offered)
    {
        var resolved = Offered(offered, OneRootFolder);

        Assert.Equal(RefusalKind.NoQualityProfile, resolved.Refusal.Kind);
        Assert.Null(resolved.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"profiles":[{"id":4}]}""")]
    [InlineData("[4]")]
    public void AnUnreadableProfileListIsTheSameStopAsAnEmptyOne(string offered)
    {
        Assert.Equal(
            RefusalKind.NoQualityProfile,
            Offered(offered, OneRootFolder).Refusal.Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""[{"path":""}]""")]
    [InlineData("""[{"path":"   "}]""")]
    [InlineData("""[{"id":1,"accessible":true}]""")]
    public void AnUnreadableRootFolderListIsTheSameStopAsAnEmptyOne(string offered)
    {
        Assert.Equal(
            RefusalKind.NoRootFolder,
            Offered(UnsortedProfiles, offered).Refusal.Kind);
    }

    [Theory]
    [InlineData(
        """[{"path":"/gone","accessible":false},{"path":"/films","accessible":true},{"path":"/more","accessible":true}]""",
        "/films")]
    [InlineData(
        """[{"path":"/films","accessible":true},{"path":"/more","accessible":true}]""", "/films")]
    [InlineData(
        """[{"path":"/gone","accessible":false},{"path":"/away","accessible":false}]""", "/gone")]
    [InlineData("""[{"path":"/films"},{"path":"/more","accessible":true}]""", "/films")]
    public void TheRootFolderTakenIsTheFirstAvailableOneAndTheFirstOneWhereNoneIs(
        string offered, string expected)
    {
        Assert.Equal(
            expected, Offered(UnsortedProfiles, offered).Value?.RootFolderPath);
    }

    // A Whisparr that offers nothing is not one that dropped the chosen profile.
    [Fact]
    public void AnEmptyListIsTheSameStopWhateverWasChosen()
    {
        var chosen = new ChosenQualityProfile { Id = 1, Name = "HD Films" };

        Assert.Equal(
            RefusalKind.NoQualityProfile,
            Offered(EmptyList, OneRootFolder, chosen).Refusal.Kind);
        Assert.Equal(
            RefusalKind.NoRootFolder,
            Offered(UnsortedProfiles, EmptyList, chosen).Refusal.Kind);
    }

    private static Resolved<AddDefaults> Offered(
        string profiles, string rootFolders, ChosenQualityProfile? chosen = null)
    {
        var offered = OfferedRootFolder.ListIn(rootFolders) ?? [];
        return AddDefaultsResolver.RunWide(QualityProfileProjector.ListIn(profiles), offered, offered, chosen);
    }
}
