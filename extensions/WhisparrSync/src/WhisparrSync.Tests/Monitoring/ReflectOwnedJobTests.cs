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
// expected sentence is transcribed by hand from the source. Composing one from SentenceFor would
// agree with a sentence that changed underneath it.
public sealed class ReflectOwnedJobTests
{
    private const string SettingIsOff = "No files were handed to Whisparr: its hard-link setting is off.";

    private const string SettingUnreadable =
        "No files were handed to Whisparr: its hard-link setting could not be read.";

    private const string AttachedNothing = "0 recorded by Whisparr, 0 refused.";

    private const string NoRootToCompare =
        "No files were handed to Whisparr: it declared no root folder, so whether an import would "
        + "copy the data could not be checked.";

    [Fact]
    public async Task ARunTheLinkingSettingStoppedSaysWhichSettingStoppedIt()
    {
        var run = await RunAsync(Stopped(ReflectOwnedSkipReason.HardLinksOff));

        var line = ReflectOwnedJob.SummaryOf(run);
        Assert.Equal(SettingIsOff, line);
    }

    [Fact]
    public async Task ARunWhoseLinkingSettingCouldNotBeReadSaysThatInstead()
    {
        var run = await RunAsync(
            Stopped(ReflectOwnedSkipReason.HardLinkSettingUnreadable));

        var line = ReflectOwnedJob.SummaryOf(run);
        Assert.Equal(SettingUnreadable, line);
    }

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

    // An aim that failed for any other reason says nothing about the hard-link setting. Naming the
    // setting would send the reader to a value nobody read.
    [Fact]
    public async Task ARunThatCouldNotBeAimedForAnyOtherReasonReportsAsARunThatAttachedNothing()
    {
        var run = await RunAsync((_, _) => Task.FromResult<EntityLinkAiming?>(null));

        var line = ReflectOwnedJob.SummaryOf(run);
        Assert.Equal(AttachedNothing, line);
    }

    private static Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> Stopped(
        ReflectOwnedSkipReason reason)
        => Aimed(new ReflectOwnedAim(null, reason));

    private static Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> Acting()
        => Aimed(
            new ReflectOwnedAim(
                new ReflectOwnedAiming(
                    (folder, _) => Task.FromResult(
                        new AddressedFolder(folder, null, "/config/library", [])),
                    (_, _) => Task.FromResult(true)),
                null));

    private static Func<IServiceProvider, CancellationToken, Task<EntityLinkAiming?>> Aimed(
        ReflectOwnedAim link)
    {
        var links = new InMemoryTreeLinks();

        return (_, _) => Task.FromResult<EntityLinkAiming?>(new EntityLinkAiming(
            MetadataSource.StashDb,
            link,
            new TreeAiming([], new TreeReconcileStep(links), links, (_, _, _) => AsyncEnumerable.Empty<string>()),
            (_, _) => Task.FromResult(new SceneOnInstance(MissingSceneState.NotAdded, null)),
            (_, _, _) => Task.FromResult(TreeRelocation.NothingToCompare),
            (_, _) => Task.FromResult<WhisparrResponse?>(null),
            (_, _, _) => Task.CompletedTask));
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
