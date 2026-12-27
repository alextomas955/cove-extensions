using WhisparrSync.Addressing;
using WhisparrSync.Contracts;

namespace WhisparrSync.Tests.Addressing;

// The outbound pair mirrors the import refusals: one entry per root rather than per folder, so a
// library of any size leaves these the same length.
public sealed class OutboundRefusalProjectorTests
{
    private const string CoveRoot = "D:/Media";

    [Fact]
    public void ARunThatCouldNotAddressARootStoresTheReasonAndThePathsTried()
    {
        var folded = OutboundRefusalProjector.Fold(
            [],
            [Refused(CoveRoot, FolderAgreementRefusal.NothingResolved, "/data/Blue Harbor/a.mp4")], byARun: true);

        var entry = Assert.Single(folded);
        Assert.Equal(CoveRoot, entry.Root);
        Assert.Equal(FolderAgreementRefusal.NothingResolved, entry.Refusal);
        Assert.Equal(["/data/Blue Harbor/a.mp4"], entry.PathsTried);
    }

    // An entry that accumulated would grow with the runs an operator makes and would report a
    // reason that no longer holds.
    [Fact]
    public void ASecondRunOverOneRootReplacesItsEntry()
    {
        var first = OutboundRefusalProjector.Fold(
            [],
            [Refused(CoveRoot, FolderAgreementRefusal.NothingResolved, "/data/a.mp4")], byARun: true);

        var second = OutboundRefusalProjector.Fold(
            first,
            [Refused(CoveRoot, FolderAgreementRefusal.InstanceDeclaresNoRoot)], byARun: true);

        var entry = Assert.Single(second);
        Assert.Equal(FolderAgreementRefusal.InstanceDeclaresNoRoot, entry.Refusal);
        Assert.Empty(entry.PathsTried);
    }

    [Fact]
    public void ARunKeepsTheEntryOfARootItDidNotRefuse()
    {
        var stored = OutboundRefusalProjector.Fold(
            [], [Refused("/shared", FolderAgreementRefusal.ProbeCouldNotBeRead)], byARun: true);

        var folded = OutboundRefusalProjector.Fold(
            stored, [Refused(CoveRoot, FolderAgreementRefusal.NothingResolved)], byARun: true);

        Assert.Equal(["/shared", CoveRoot], folded.Select(entry => entry.Root));
    }

    [Fact]
    public void TwoSpellingsOfOneRootDifferingOnlyByATrailingSeparatorAreOneEntry()
    {
        var stored = OutboundRefusalProjector.Fold(
            [], [Refused(CoveRoot + "/", FolderAgreementRefusal.NothingResolved)], byARun: true);

        Assert.Equal(CoveRoot, Assert.Single(stored).Root);
        Assert.Single(OutboundRefusalProjector.Fold(
            stored, [Refused(CoveRoot, FolderAgreementRefusal.NothingResolved)], byARun: true));
    }

    [Fact]
    public void AMappingIsStoredOncePerRootAndABlankPathRemovesIt()
    {
        var stored = OutboundRefusalProjector.WithMapping([], CoveRoot, "/data");
        Assert.Equal("/data", Assert.Single(stored).InstanceRoot);

        var moved = OutboundRefusalProjector.WithMapping(stored, CoveRoot + "/", "/mnt/media");
        Assert.Equal("/mnt/media", Assert.Single(moved).InstanceRoot);

        Assert.Empty(OutboundRefusalProjector.WithMapping(moved, CoveRoot, "  "));
    }

    private static FolderAddressRefusal Refused(
        string coveRoot, FolderAgreementRefusal refusal, params string[] tried)
        => new(coveRoot, refusal, tried);
}
