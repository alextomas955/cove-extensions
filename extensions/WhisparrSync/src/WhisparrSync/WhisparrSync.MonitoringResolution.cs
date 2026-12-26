using Microsoft.Extensions.Logging;
using WhisparrSync.Adding;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Identity;
using WhisparrSync.Monitoring;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync;

public sealed partial class WhisparrSync
{
    // The address and the key are read off the one binding, and Instance is the client bound to
    // that same binding. Source is the metadata source that instance identifies scenes by, read once
    // when the target is resolved, and null where the instance did not say: a verb resolving an
    // identity refuses on it rather than guessing a namespace. SourceAnswered is false where that
    // read got no answer at all, and SourceStatus is the status of an answer that named no source.
    // PageAddress is where the Open in Whisparr links are built.
    // Unanswered counts the contained requests sent through this target.
    private sealed record MonitoringTarget(
        WhisparrBinding Binding,
        WhisparrInstance Instance,
        MetadataSource? Source,
        bool SourceAnswered,
        Uri PageAddress)
    {
        internal int? SourceStatus { get; init; }

        // The quality profile the reader chose in this Whisparr, as it was stored when the target was
        // resolved. Null where none was chosen in it.
        internal ChosenQualityProfile? ChosenProfile { get; init; }

        internal UnansweredRequests Unanswered { get; } = new();

        internal FolderAddressTarget Folders => new(Binding, Instance);

        internal SceneRegistrar Registrar(ILogger log) => new(Folders, Unanswered, log);

        // Why a verb refuses where Source is null.
        internal MonitorRefusalKind SourceRefusal
            => (SourceAnswered, SourceStatus) switch
            {
                (false, _) => MonitorRefusalKind.DidNotReachWhisparr,
                (_, { } status) when WhisparrResponse.OutcomeOf(status) is not MonitorRefusalKind.None
                    => MonitorRefusalKind.InstanceRefused,
                _ => MonitorRefusalKind.MetadataSourceNotRead,
            };
    }

    // The identity a verb names the entity by, in the target's source. A target whose source was not
    // read answers why, which every verb already reports.
    private static async Task<Monitoring.IdentityResolution> IdentityOfAsync(
        EntityIdentityPort identities,
        WhisparrEntityKind kind,
        int coveId,
        MonitoringTarget target,
        CancellationToken ct)
        => target.Source is { } source
            ? await identities.ResolveAsync(kind, coveId, source, ct).ConfigureAwait(false)
            : new Monitoring.IdentityResolution(null, target.SourceRefusal);

    private static async Task<MonitoringTarget?> ResolveTargetAsync(
        WhisparrAccess whisparr,
        CancellationToken ct)
    {
        var (options, credentials, instances, _, _, _) = whisparr;

        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        var binding = await OutboundPair.BindingAsync(credentials, ct).ConfigureAwait(false);
        if (binding is null)
        {
            return null;
        }

        if (whisparr.CheckedAddress is { } checkedAddress
            && !ConnectionTester.IsSameAddress(checkedAddress, binding.BaseAddress.ToString()))
        {
            throw new ConnectionChangedException();
        }

        var source = await whisparr.SourceAsync(binding, ct).ConfigureAwait(false);
        return new MonitoringTarget(
            binding,
            instances(binding),
            source.Source,
            source.Answered,
            WhisparrWebPage.AddressFor(stored.WhisparrWebAddress, binding))
        {
            SourceStatus = source.StatusCode,
            ChosenProfile = SettingsProjector.ChosenAt(stored.Connection, binding.BaseAddress.ToString()),
        };
    }

    // What an add names, with its root taken from the files of what is being added.
    private static async Task<AddDefaultsResolution> ReadAddDefaultsAsync(
        MonitoringTarget target,
        ILogger log,
        ChooseRoot chooseRoot,
        CancellationToken ct)
    {
        var (runWide, rootFolders) = await ReadRunWideAddAsync(target, log, ct).ConfigureAwait(false);

        return runWide.Defaults is { } defaults
            ? await chooseRoot(defaults, rootFolders, ct).ConfigureAwait(false)
            : runWide;
    }

    // The profile and the root an add names are the instance's own, read rather than assumed: an add
    // naming either one the instance does not hold is refused by it. An answer that is not a success
    // lists nothing, so it is refused as itself and not as an instance that offers none.
    private static async Task<(AddDefaultsResolution RunWide, IReadOnlyList<OfferedRootFolder> RootFolders)>
        ReadRunWideAddAsync(MonitoringTarget target, ILogger log, CancellationToken ct)
    {
        var profiles = await ContainedAsync(
            () => target.Instance.ReadQualityProfilesAsync(ct), target, log, ct).ConfigureAwait(false);
        if (profiles?.Outcome() is not MonitorRefusalKind.None)
        {
            return (AddDefaultsResolution.Refused(
                profiles?.Outcome() ?? MonitorRefusalKind.DidNotReachWhisparr), []);
        }

        var roots = await ContainedAsync(
            () => target.Instance.ReadRootFoldersAsync(ct), target, log, ct).ConfigureAwait(false);
        if (roots?.Outcome() is not MonitorRefusalKind.None)
        {
            return (AddDefaultsResolution.Refused(
                roots?.Outcome() ?? MonitorRefusalKind.DidNotReachWhisparr), []);
        }

        return (
            AddDefaultsProjector.From(profiles.Body, roots.Body, target.ChosenProfile),
            AddDefaultsProjector.RootFoldersIn(roots.Body));
    }

    // A failure is contained rather than propagated, because the route's declared results hold no
    // failure. Null stands for a request whose answer did not arrive.
    private static Task<WhisparrResponse?> ContainedAsync(
        Func<Task<WhisparrResponse>> request,
        MonitoringTarget target,
        ILogger log,
        CancellationToken ct)
        => ContainedAsync<WhisparrResponse?>(
            async () => await request().ConfigureAwait(false), target, null, log, ct);

    // A read that raised produced no whole answer, which the caller tells apart from an answer
    // through the value it passes for dropped.
    private static async Task<T> ContainedAsync<T>(
        Func<Task<T>> read,
        MonitoringTarget target,
        T dropped,
        ILogger log,
        CancellationToken ct)
    {
        var answered = await Containment.AnswerOrNullAsync(
            async () => Tuple.Create(await read().ConfigureAwait(false)),
            Containment.Entities,
            target.Binding,
            log,
            ct).ConfigureAwait(false);
        if (answered is null)
        {
            target.Unanswered.NotAnswered();
            return dropped;
        }

        target.Unanswered.Answered();
        return answered.Item1;
    }
}
