using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// The behavioural half of the never-search guarantee, over every add body the seam composes; the
// member-level half is in the invariant group. The guarantee is not that no
// grabbing verb is reachable. It is that exactly one named gesture reaches exactly one, and every
// other mounted verb reaches none.
public sealed class NonGrabbingBodyTests
{
    // A body carrying a spelling its resource does not declare is composed for another schema. The
    // instance discards it, so this product would be reading a suppression it never applied.
    [Fact]
    public void NoAddCarriesASuppressionSpellingItsResourceDoesNotDeclare()
    {
        var composed = ComposedAdds.All();

        Assert.NotEmpty(composed);
        Assert.All(
            composed,
            added => Assert.All(
                ComposedAdds.EverySuppressionSpelling.Except(added.SuppressionPaths),
                undeclared => Assert.DoesNotContain(
                    undeclared.Split('.')[^1],
                    added.Body.ToJsonString(),
                    StringComparison.Ordinal)));
    }

    // Presence is asserted apart from the value. Omission happened to be safe on the builds this
    // was measured against, which is a property of those builds rather than of the contract.
    [Fact]
    public void EveryEnumeratedAddCarriesItsResourcesSuppressionSpellingsPresentAndFalse()
        => Assert.All(
            ComposedAdds.All(),
            added =>
            {
                Assert.NotEmpty(added.SuppressionPaths);
                Assert.All(
                    added.SuppressionPaths,
                    path => Assert.NotNull(ComposedAdds.At(added.Body, path)));
                Assert.All(
                    added.SuppressionPaths,
                    path => Assert.False(ComposedAdds.At(added.Body, path)!.GetValue<bool>()));
            });

    // Searched as serialised text rather than at a known member, so a name nested at any depth is
    // caught. A composed command body is not the only way a name could arrive.
    [Fact]
    public void NoNonGrabbingBodyNamesAGrabbingCommand()
    {
        var bodies = ComposedAdds.EveryNonGrabbingBody();

        Assert.NotEmpty(bodies);
        Assert.NotEmpty(ComposedAdds.GrabbingCommandNames);
        Assert.All(
            bodies,
            body => Assert.All(
                ComposedAdds.GrabbingCommandNames,
                name => Assert.DoesNotContain(name, body.ToJsonString(), StringComparison.Ordinal)));
    }

    // Absence and false are both admissible: the flag flips and the refreshes carry no such member
    // at all, and what is refused is one present and true. The adds are asserted present-and-false
    // separately.
    [Fact]
    public void NoNonGrabbingBodyCarriesASuppressionSpellingSetTrue()
    {
        var bodies = ComposedAdds.EveryNonGrabbingBody();
        var paths = ComposedAdds.EverySuppressionSpelling;

        Assert.NotEmpty(bodies);
        Assert.NotEmpty(paths);
        Assert.All(
            bodies,
            body => Assert.All(
                paths,
                path => Assert.NotEqual<bool?>(
                    true, ComposedAdds.At(body, path)?.GetValue<bool>())));
    }

    // The member set is asserted rather than a spelling's absence, so a field the instance holds
    // for that scene cannot ride out on this request whatever it is called. Read off the composed
    // body, so no search flag is absent by an omission default nobody measured.
    [Fact]
    public void TheSceneMonitorBodyCarriesTheFlagAndNoOtherMember()
    {
        foreach (var monitored in new[] { true, false })
        {
            var body = ComposedBody.Of(WhisparrBodyProjector.SceneMonitorPatch(monitored));

            Assert.Equal(["monitored"], body.Select(member => member.Key).ToList());
            Assert.Equal(monitored, body["monitored"]!.GetValue<bool>());
            Assert.All(
                ComposedAdds.EverySuppressionSpelling,
                path => Assert.Null(ComposedAdds.At(body, path)));
        }
    }

    // The instance validates the title as non-empty and binds it as movieTitle, so the spelling is
    // asserted as well as the presence: a body naming the identifier alone, or naming a plain
    // title, is refused and nothing is excluded. The instance's own exclusion form always carries
    // a type. The member set is asserted too, so the reason stays the instance's own to fill.
    [Fact]
    public void TheSceneExclusionBodyCarriesTheForeignIdAMovieTitleAndTheSceneType()
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.SceneExclusion(
            "9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b", "Poolside Afternoon"));

        Assert.Equal(
            ["foreignId", "movieTitle", "type"], body.Select(member => member.Key).Order().ToList());
        Assert.Equal(
            "9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b", body["foreignId"]!.GetValue<string>());
        Assert.Equal("Poolside Afternoon", body["movieTitle"]!.GetValue<string>());
        Assert.Equal("scene", body["type"]!.GetValue<string>());
        Assert.All(
            ComposedAdds.EverySuppressionSpelling,
            path => Assert.Null(ComposedAdds.At(body, path)));
    }

    // The instance replaces the row with the body and refuses one with no title.
    [Fact]
    public void TheBodyThatTakesOverAnExclusionNamesItsRowTheSceneAndAPersonsReason()
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.PersonsSceneExclusion(
            57, "9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b", "Poolside Afternoon"));

        Assert.Equal(
            ["foreignId", "id", "movieTitle", "reason", "type"],
            body.Select(member => member.Key).Order().ToList());
        Assert.Equal(57, body["id"]!.GetValue<int>());
        Assert.Equal(
            "9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b", body["foreignId"]!.GetValue<string>());
        Assert.Equal("Poolside Afternoon", body["movieTitle"]!.GetValue<string>());
        Assert.Equal("scene", body["type"]!.GetValue<string>());
        Assert.Equal("manual", body["reason"]!.GetValue<string>());
    }

    // The instance refuses a blank title, so a scene the library gives no title is still excluded.
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void ASceneWithNoTitleIsNamedByItsIdentifierInTheExclusionList(string? title)
    {
        var body = ComposedBody.Of(WhisparrBodyProjector.SceneExclusion(
            "9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b", title));

        Assert.Equal(
            "Scene 9b6a0f8e-5f2c-4a1d-8b7e-2c3d4e5f6a7b", body["movieTitle"]!.GetValue<string>());
    }
}
