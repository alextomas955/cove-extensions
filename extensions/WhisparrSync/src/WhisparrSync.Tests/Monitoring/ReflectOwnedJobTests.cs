using Cove.Core.Auth;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Addressing;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Import;
using WhisparrSync.Linking;
using WhisparrSync.Missing;
using WhisparrSync.Monitoring;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Monitoring;

// The run's line is the only place this path is reported, so it has to carry the reason. Every
// expected sentence is transcribed by hand from the source. Composing one from the source would
// agree with a sentence that changed underneath it.
public sealed class ReflectOwnedJobTests
{
    private const string AttachedNothing = "0 imported by Whisparr.";

    private const string NoRootToCompare =
        "No files were linked: Whisparr has no root folder, so Cove could not check whether an "
        + "import would copy the data.";

    // The root list is what the cross-root guard compares against, and an import that crosses two
    // roots copies the bytes in full. A run that linked with the guard unapplied would read the
    // same as one that linked safely, so it stops instead and says why. No library is registered,
    // so a run that went on to walk the entity's scenes would throw.
    [Fact]
    public async Task ARunWhoseInstanceRootsCouldNotBeReadLinksNothingAndSaysSo()
    {
        var run = await RunAsync(
            Acting(), UnreadableRoots(), TestContext.Current.CancellationToken);

        Assert.Equal(NoRootToCompare, ReflectOwnedJob.SummaryOf(run));
    }

    [Fact]
    public async Task ARunThatCouldNotBeAimedReportsAsARunThatAttachedNothing()
    {
        var run = await RunAsync((_, _) => Task.FromResult<EntityLinkAiming?>(null));

        var line = ReflectOwnedJob.SummaryOf(run);
        Assert.Equal(AttachedNothing, line);
    }

    private static Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> Acting()
    {
        var link = new ReflectOwnedAiming(
            (folder, _) => Task.FromResult(
                new AddressedFolder(folder, null, "/config/library", [])),
            (_, _) => Task.FromResult<WhisparrResponse?>(null),
            (_, _) => Task.FromResult<WhisparrResponse?>(null));
        var links = new InMemoryTreeLinks();

        return (_, _) => Task.FromResult<EntityLinkAiming?>(new EntityLinkAiming(
            MetadataSource.StashDb,
            link,
            new TreeAiming([], new TreeReconcileStep(links), links, (_, _, _) => AsyncEnumerable.Empty<string>()),
            (_, _) => Task.FromResult(new SceneOnInstance(MissingSceneState.NotAdded, null)),
            (_, _, _) => Task.FromResult(TreeRelocation.NothingToCompare),
            (_, _) => Task.FromResult<WhisparrResponse?>(null),
            (_, _, _) => Task.CompletedTask,
            (_, _) => Task.FromResult(ReflectOwnedJob.Untaken)));
    }

    private static Task<ReflectOwnedRun> RunAsync(
        Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> aiming)
        => RunAsync(aiming, InstanceRoots.Of(), TestContext.Current.CancellationToken);

    private static async Task<ReflectOwnedRun> RunAsync(
        Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> aiming,
        ReportedRootPort roots,
        CancellationToken ct)
    {
        var services = new ServiceCollection();
        services.AddScoped<ICurrentPrincipalAccessor>(_ => FakePrincipalAccessor.WithPermissions());
        services.AddScoped(_ => roots);
        await using var provider = services.BuildServiceProvider();

        return await ReflectOwnedJob.RunAsync(
            WhisparrEntityKind.Studio,
            7,
            provider.GetRequiredService<IServiceScopeFactory>(),
            aiming,
            null,
            ct);
    }

    // An instance that answers nothing at all, so the roots it declares cannot be established.
    private static ReportedRootPort UnreadableRoots()
    {
        var instance = new RecordingWhisparrClient();
        instance.Unreachable.Add(nameof(IWhisparrClient.ReadRootFoldersAsync));
        return InstanceRoots.ReadFrom(instance);
    }
}
