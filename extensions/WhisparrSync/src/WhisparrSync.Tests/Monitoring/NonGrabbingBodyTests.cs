using Cove.Core.Interfaces;
using WhisparrSync.Contracts;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// The behavioural half of the never-search guarantee, over every add body the seam composes; the
// member-level half is in the invariant group. The guarantee is not that no
// grabbing verb is reachable. It is that exactly one named gesture reaches exactly one, and every
// other mounted verb reaches none.
public sealed class NonGrabbingBodyTests
{
    private static CancellationToken TestCt => TestContext.Current.CancellationToken;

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
    // separately. Every spelling is read over every body, because a body cloned from what an
    // instance answered carries whatever that instance holds.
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

    // The resource carries the user's own flags, so a clone that left them alone would re-assert
    // them on a request this product originated. What the resource carried is asserted first, so a
    // fixture losing either spelling fails here rather than making the rest vacuous. Overwritten
    // rather than removed: removal would rest on the instance defaulting an absent member to
    // false, which was never measured.
    [Fact]
    public void AScopeChangeOverwritesBothSuppressionSpellingsOnWhatTheInstanceHeld()
    {
        // What a resource cloned back out can be carrying.
        string[] paths = [ComposedAdds.TopLevelSuppression, ComposedAdds.SceneSuppression];
        var scopeChanges = ComposedAdds.EveryScopeChange();

        // The resource holds both spellings true, so overwriting is what is being asserted.
        Assert.All(
            paths,
            path => Assert.True(ComposedAdds.At(ComposedAdds.Held(), path)!.GetValue<bool>()));

        Assert.NotEmpty(scopeChanges);
        Assert.All(
            scopeChanges,
            body =>
            {
                Assert.All(paths, path => Assert.NotNull(ComposedAdds.At(body, path)));
                Assert.All(
                    paths, path => Assert.False(ComposedAdds.At(body, path)!.GetValue<bool>()));
            });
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

    // Every index rather than the last: a grab issued before the add would be just as acquiring.
    // Paired with an assertion that the log holds an acting verb, so a gesture that reached the
    // instance not at all cannot satisfy this.
    [Fact]
    public async Task AWholeMonitorGestureOnEachKindHoldsNoGrabbingVerbAtAnyPosition()
    {
        await using var host = await MonitorHost.CreateAsync();
        var studioId = await host.SeedStudioAsync(
            MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
        var performerId = await host.SeedPerformerAsync(
            MonitorHost.StoredEndpoint, MonitorHost.PerformerRemoteIdValue);

        Assert.Equal(
            MonitorRefusalKind.None, (await host.MonitorAsync("studio", studioId)).Refusal);
        Assert.Equal(
            MonitorRefusalKind.None, (await host.MonitorAsync("performer", performerId)).Refusal);

        Assert.Contains(
            host.Client.Verbs,
            verb => OutboundSeam.VerbClassByMember[verb] == WhisparrVerbClass.Act);
        Assert.All(
            host.Client.Verbs,
            verb => Assert.NotEqual(
                WhisparrVerbClass.Grab, OutboundSeam.VerbClassByMember[verb]));
    }

    // Every index rather than the last, for the reason the whole-gesture case above gives. Each
    // verb is driven on its own host and its log asserted non-empty, so a verb that reached the
    // instance not at all cannot satisfy this.
    [Fact]
    public async Task EveryMountedEntityVerbButTheSearchReachesNoGrabbingVerb()
    {
        var mounted = ComposedAdds.MountedEntityVerbs();
        var nonGrabbing = mounted
            .Except(ComposedAdds.GrabbingEntityVerbs, StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(mounted);
        Assert.Equal(
            ComposedAdds.GrabbingEntityVerbs,
            mounted.Except(nonGrabbing, StringComparer.Ordinal));

        List<string> recorded = [];
        foreach (var verb in nonGrabbing)
        {
            await using var host = await MonitorHost.CreateAsync(
                libraryConfig: new CoveConfiguration { CovePaths = [new CovePath { Path = "/library" }] });
            host.Client.Answering(nameof(RecordingWhisparrClient.SetStudioScopeAsync), RecordingWhisparrClient.Json(200, "{}"));
            host.Client.Answering(nameof(RecordingWhisparrClient.SetStudioMonitoredAsync), RecordingWhisparrClient.Json(200, "{}"));
            host.Client
                .Answering(
                    nameof(IWhisparrClient.ReadStudioAsync),
                    RecordingWhisparrClient.Json(200, """{"id":9,"monitored":false}"""))
                .AnsweringCatalogueReads(false);

            var studioId = await host.SeedStudioAsync(
                MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);
            await host.SeedStudioFileAsync(studioId, "/library/vixen/2026");
            await host.ShareTheLibraryMountAsync();

            var answered = await host.PostRawAsync(
                "studio", studioId, verb, """{"scope":"futureScenes"}""");
            Assert.True(answered.IsSuccessStatusCode, verb);

            // Driven to completion: a verb whose work is enqueued has issued nothing yet, and the
            // requests that would grab are the run's rather than the route's.
            if (host.Jobs.Enqueued.Count > 0)
            {
                await host.Jobs.RunLastAsync(new RecordingJobProgress(), TestCt);
            }

            Assert.NotEmpty(host.Client.Verbs);
            Assert.All(
                host.Client.Verbs,
                sent => Assert.NotEqual(
                    WhisparrVerbClass.Grab, OutboundSeam.VerbClassByMember[sent]));
            recorded.AddRange(host.Client.Verbs);
        }

        Assert.Contains(
            recorded, sent => OutboundSeam.VerbClassByMember[sent] == WhisparrVerbClass.Act);
    }

    // The same rule as the entity-verb case above, over the per-scene routes.
    [Fact]
    public async Task EveryMountedSceneVerbButTheSearchReachesNoGrabbingVerb()
    {
        const string sceneId = "3c0a6b21-9f7d-4c58-a3e2-71b0d4f5e8a9";

        var mounted = ComposedAdds.MountedSceneVerbs();
        var nonGrabbing = mounted
            .Except(ComposedAdds.GrabbingSceneVerbs, StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(mounted);
        Assert.Equal(
            ComposedAdds.GrabbingSceneVerbs,
            mounted.Except(nonGrabbing, StringComparer.Ordinal));

        List<string> recorded = [];
        foreach (var verb in nonGrabbing)
        {
            await using var host = await MonitorHost.CreateAsync();
            host.Client.Answering(nameof(RecordingWhisparrClient.AddSceneAsync), RecordingWhisparrClient.Json(200, "{}"));
            var studioId = await host.SeedStudioAsync(
                MonitorHost.StoredEndpoint, MonitorHost.StudioRemoteIdValue);

            var answered = await host.PostRawAsync(
                "studio", studioId, $"missing/{sceneId}/{verb}", "{}");
            Assert.True(answered.IsSuccessStatusCode, verb);

            Assert.NotEmpty(host.Client.Verbs);
            Assert.All(
                host.Client.Verbs,
                sent => Assert.NotEqual(
                    WhisparrVerbClass.Grab, OutboundSeam.VerbClassByMember[sent]));
            recorded.AddRange(host.Client.Verbs);
        }

        Assert.Contains(
            recorded, sent => OutboundSeam.VerbClassByMember[sent] == WhisparrVerbClass.Act);
    }
}
