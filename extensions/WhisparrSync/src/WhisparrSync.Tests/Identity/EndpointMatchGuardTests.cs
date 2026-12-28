using WhisparrSync.Identity;

namespace WhisparrSync.Tests.Identity;

// Every expectation was copied by hand from Cove's own two private methods. Some are surprising.
// They are pinned as Cove's answer.
public sealed class EndpointMatchGuardTests
{
    [Fact]
    public void TheHostsOwnWorkedPairIsOneSource()
    {
        Assert.True(EndpointMatchGuard.SameSource(
            "https://api.theporndb.net/", "https://theporndb.net/graphql"));
    }

    // An address with a host is matched by its domain. Text with no host in it is matched as text.
    [Theory]
    [InlineData("https://stashdb.org/graphql/", "  https://stashdb.org/graphql  ")]
    [InlineData("my box/", "  my box  ")]
    public void ATrailingSeparatorAndSurroundingWhitespaceAreOneSource(string a, string b)
        => Assert.True(EndpointMatchGuard.SameSource(a, b));

    [Theory]
    [InlineData("HTTPS://STASHDB.ORG/GRAPHQL", "https://stashdb.org/graphql")]
    [InlineData("MY BOX", "my box")]
    public void LetterCaseAloneIsOneSource(string a, string b)
        => Assert.True(EndpointMatchGuard.SameSource(a, b));

    [Fact]
    public void TwoTextsWithNoHostAreNotOneSourceForHavingNone()
        => Assert.False(EndpointMatchGuard.SameSource("my box", "another box"));

    [Fact]
    public void GenuinelyDifferentDomainsAreNotOneSource()
    {
        Assert.False(EndpointMatchGuard.SameSource(
            "https://stashdb.org/graphql", "https://theporndb.net/graphql"));
    }

    [Fact]
    public void AnAbsentEndpointIsNotTheSameSourceAsAPresentOne()
    {
        Assert.False(EndpointMatchGuard.SameSource(null, "https://stashdb.org/graphql"));
    }

    [Fact]
    public void AThreeLabelHostReducesToItsLastTwoLabels()
    {
        Assert.Equal("stashdb.org", EndpointMatchGuard.RegistrableDomain("https://api.stashdb.org/graphql"));
    }

    [Fact]
    public void ATwoLabelHostIsKeptWhole()
    {
        Assert.Equal("stashdb.org", EndpointMatchGuard.RegistrableDomain("https://stashdb.org"));
    }

    // Cove's comment beside the rule says a leading www. is dropped, and no step in its code drops
    // one: a three-label www host loses it to the reduction to two labels, and a two-label one
    // keeps it.
    [Fact]
    public void AThreeLabelWwwHostLosesItsLeadingLabelAndATwoLabelOneDoesNot()
    {
        Assert.Equal("fansdb.cc", EndpointMatchGuard.RegistrableDomain("https://www.fansdb.cc"));
        Assert.Equal("www.cc", EndpointMatchGuard.RegistrableDomain("https://www.cc"));
    }

    // Cove treats a public suffix of several labels as two labels, so two unrelated sites under one
    // read as one source.
    [Fact]
    public void AMultiLabelPublicSuffixIsTreatedAsTwoLabels()
    {
        Assert.Equal("co.uk", EndpointMatchGuard.RegistrableDomain("https://a.example.co.uk/graphql"));
        Assert.True(EndpointMatchGuard.SameSource(
            "https://a.example.co.uk/graphql", "https://b.other.co.uk/graphql"));
    }

    [Fact]
    public void AnInputThatIsNotAnAbsoluteUrlIsRetriedWithASchemePrepended()
    {
        Assert.Equal("stashdb.org", EndpointMatchGuard.RegistrableDomain("stashdb.org/graphql"));
    }

    [Fact]
    public void ABlankInputHasNoRegistrableDomain()
    {
        Assert.Equal("", EndpointMatchGuard.RegistrableDomain(null));
        Assert.Equal("", EndpointMatchGuard.RegistrableDomain(""));
        Assert.Equal("", EndpointMatchGuard.RegistrableDomain("   "));
    }

    [Fact]
    public void TwoBlanksAreOneSource()
        => Assert.True(EndpointMatchGuard.SameSource("   ", ""));
}
