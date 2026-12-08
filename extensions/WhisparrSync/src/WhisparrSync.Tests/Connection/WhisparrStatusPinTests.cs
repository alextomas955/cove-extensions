using WhisparrSync.Connection;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Connection;

// Every expected value here was transcribed by hand from a response a live instance produced, and
// names the build it came from. The captured document is an input; no expectation is read out of it.
public sealed class WhisparrStatusPinTests
{
    private const string StatusFixture = "whisparr-v5-5.0.0.320-system-status.json";

    // The branch the build reported is not one a managed reading may depend on.
    [Fact]
    public void TheCapturedDocumentNamesWhisparrAndReadsAsAVersionThisProductManages()
    {
        var document = Read();
        var reading = VersionDetector.Read(document);

        Assert.Equal("Whisparr", document.AppName);
        Assert.True(reading.Managed);
        Assert.Equal("5.0.0.320", reading.Version);
        Assert.Equal("develop", reading.Branch);
    }

    private static WhisparrStatusDocument Read()
    {
        var document = WhisparrStatusDocument.Parse(ProbeFixtures.Read(StatusFixture));
        Assert.NotNull(document);
        return document;
    }
}
