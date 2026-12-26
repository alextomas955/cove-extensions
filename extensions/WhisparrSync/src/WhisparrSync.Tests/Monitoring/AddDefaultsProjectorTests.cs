using WhisparrSync.Contracts;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// Which profile and root folder are read out of the two lists Whisparr answers, and why none is.
public sealed class AddDefaultsProjectorTests
{
    // In id order, so it answers the same id whether the code takes the first offered or the lowest.
    private const string SortedProfiles = """[{"id":1,"name":"HD-1080p"},{"id":4,"name":"Any"}]""";

    private const string ZeroFirstProfile = """[{"id":0,"name":"Any"},{"id":4,"name":"HD-1080p"}]""";

    private const string UnsortedProfiles = """[{"id":4,"name":"Any"},{"id":1,"name":"HD-1080p"}]""";

    private const string OneRootFolder = """[{"id":1,"path":"/config/library","accessible":true}]""";

    private const string EmptyList = "[]";

    // The order between the two stops is a decision: the user reads one sentence, and it names the
    // value the composition needs first.
    [Fact]
    public void BothListsEmptyAnswersTheProfileStopBecauseAProfileIsTheEarlierOne()
    {
        var resolved = Offered(EmptyList, EmptyList);

        Assert.Equal(MonitorRefusalKind.NoQualityProfile, resolved.Refusal.Kind);
        Assert.Null(resolved.Defaults);
    }

    // The fixture is ordered so the candidate answers differ: first as received is 4, lowest id is
    // 1, first by name is 1. A sort anywhere on the path changes the answer.
    [Fact]
    public void TheProfileTakenIsTheFirstOfferedAndNotTheLowestIdAndNotTheFirstByName()
    {
        var asReceived = Offered(UnsortedProfiles, OneRootFolder);

        Assert.Equal(MonitorRefusalKind.None, asReceived.Refusal.Kind);
        Assert.Equal(4, asReceived.Defaults?.QualityProfileId);

        // The same two profiles offered the other way round answer the other id, which makes the
        // assertion above about the order rather than about the pair.
        var reversed = Offered(SortedProfiles, OneRootFolder);

        Assert.Equal(1, reversed.Defaults?.QualityProfileId);
    }

    // The instance accepts a zero profile id and echoes it back. An entity stored with it monitors and can
    // never acquire anything, so no answer from the instance reveals the mistake.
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

        Assert.Equal(MonitorRefusalKind.NoQualityProfile, resolved.Refusal.Kind);
        Assert.Null(resolved.Defaults);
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
            MonitorRefusalKind.NoQualityProfile,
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
            MonitorRefusalKind.NoRootFolder,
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
            expected, Offered(UnsortedProfiles, offered).Defaults?.RootFolderPath);
    }

    // An instance that offers nothing is a different fact from one that dropped the chosen profile.
    [Fact]
    public void AnEmptyListIsTheSameStopWhateverWasChosen()
    {
        var chosen = new ChosenQualityProfile { Id = 1, Name = "HD Films" };

        Assert.Equal(
            MonitorRefusalKind.NoQualityProfile,
            Offered(EmptyList, OneRootFolder, chosen).Refusal.Kind);
        Assert.Equal(
            MonitorRefusalKind.NoRootFolder,
            Offered(UnsortedProfiles, EmptyList, chosen).Refusal.Kind);
    }

    // A hard link cannot cross a filesystem. An instance reaching two of the library's volumes mounts
    // each under its own leading segment, so a folder is registered on the root sharing that segment
    // rather than on whichever root the instance happened to list first.
    [Fact]
    public void AFolderIsRegisteredOnTheRootThatReachesItsOwnVolume()
    {
        OfferedRootFolder[] roots =
            [new("/i/cove-dev/whisparr/library", true), new("/g/tmp/whisparr-library", true)];

        Assert.Equal(
            "/g/tmp/whisparr-library",
            AddDefaultsProjector.RootReachingFrom("/g/Downloads/P/videos/Studio", roots));
        Assert.Equal(
            "/i/cove-dev/whisparr/library",
            AddDefaultsProjector.RootReachingFrom("/i/Downloads/P/videos/Studio", roots));
    }

    // A folder on a volume no declared root sits on answers none, so nothing is registered where a
    // link would copy the file instead.
    [Fact]
    public void AFolderNoRootReachesAnswersNone()
    {
        Assert.Null(
            AddDefaultsProjector.RootReachingFrom(
                "/elsewhere/videos", [new("/i/cove-dev/whisparr/library", true)]));
    }

    private static AddDefaultsResolution Offered(
        string profiles, string rootFolders, ChosenQualityProfile? chosen = null)
        => AddDefaultsProjector.From(
            QualityProfileProjector.ListIn(profiles), OfferedRootFolder.ListIn(rootFolders) ?? [], chosen);
}
