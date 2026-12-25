using System.Text.Json.Nodes;
using WhisparrSync.Addressing;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Options;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Setup;

/// <summary>One setup reading, and the address the instance was asked at.</summary>
/// <remarks>Address is null where no connection is stored.</remarks>
internal sealed record SetupReading(string? Address, SetupCheckView View);

/// <summary>Takes one setup reading: every check, in order, against the stored connection.</summary>
/// <remarks>
/// Run inside a scope elevated to System. The library-path checks read the library's own files,
/// and an anonymous reader is answered zero rows with no error, which would read as a library path
/// holding nothing to compare. A check that needs one that failed before it is reported as not run.
/// A warning check reports what it found and never stops the reading being ready.
/// </remarks>
internal sealed class SetupCheck(
    WhisparrAccess whisparr,
    ConnectionTester tester,
    LibraryPathCheck libraryPaths,
    NotificationPort notifications,
    ProviderEndpointPort providers,
    OptionsWriteGate gate,
    TimeProvider clock)
{
    internal const string HardLinkSetting = "copyUsingHardlinks";

    internal const string MonitorNewItemsSetting = "whisparrMonitorNewItems";

    // Any of these on renames the file, so they are taken together. The jav member is not read: this
    // product attaches no file to a jav item.
    private static readonly string[] RenamingMembers = ["renameMovies", "renameScenes"];

    private static readonly SetupCheckKind[] AfterTheConnection =
    [
        SetupCheckKind.MetadataSource,
        SetupCheckKind.MetadataServer,
        SetupCheckKind.RootFolders,
        SetupCheckKind.Renaming,
        SetupCheckKind.HardLinks,
        SetupCheckKind.LibraryWritable,
        SetupCheckKind.Callback,
        SetupCheckKind.MonitorNewItems,
    ];

    public async Task<SetupReading> RunAsync(CancellationToken ct)
    {
        var items = new List<SetupCheckItem>();
        var resolution = await OutboundPair.ResolveAsync(whisparr.Credentials, ct)
            .ConfigureAwait(false);
        var connection = resolution.Binding is { } binding
            ? await ConnectionReasonAsync(binding, ct).ConfigureAwait(false)
            : SetupFailureReason.NotConfigured;
        items.Add(Item(SetupCheckKind.Connection, connection));

        if (connection is not null)
        {
            items.AddRange(AfterTheConnection.Select(NotRun));
            return Reading(resolution.Address, items);
        }

        var connected = resolution.Binding!;
        var instance = whisparr.Instances(connected);

        // A reinstalled Whisparr answers at the same address and may read the other source.
        whisparr.Sources.Forget(connected);
        var source = (await whisparr.Sources.ReadAsync(whisparr.Instances, connected, ct)
            .ConfigureAwait(false)).Source;
        items.Add(Item(
            SetupCheckKind.MetadataSource, source is null ? SetupFailureReason.SourceUnread : null));
        items.Add(source is { } read
            ? Warned(
                SetupCheckKind.MetadataServer,
                await MetadataServerReasonAsync(read, ct).ConfigureAwait(false))
            : NotRun(SetupCheckKind.MetadataServer));

        var roots = await libraryPaths.RootFolderItemsAsync(connected, instance, items, ct)
            .ConfigureAwait(false);

        // Recorded where the folder section reads it, because a run, which records the same
        // refusals, cannot start while a root fails. Without this the section never offers the path.
        await OutboundRefusalProjector.RecordAsync(
            gate, whisparr.Options, roots.Refused, roots.Agreed, ct).ConfigureAwait(false);

        items.Add(Item(
            SetupCheckKind.Renaming,
            RenamingReason(await BodyOfAsync(
                    () => instance.ReadNamingSettingsAsync(ct), connected, ct)
                .ConfigureAwait(false))));
        items.Add(Item(
            SetupCheckKind.HardLinks,
            HardLinkReason(await BodyOfAsync(
                    () => instance.ReadHardlinkSettingAsync(ct), connected, ct)
                .ConfigureAwait(false))));

        if (roots.Agreed.Count == 0)
        {
            items.Add(NotRun(SetupCheckKind.LibraryWritable));
        }
        else
        {
            items.AddRange(roots.Agreed.Select(coveRoot =>
                Item(SetupCheckKind.LibraryWritable, libraryPaths.WritableReason(coveRoot)) with
                {
                    Subject = coveRoot,
                }));
        }

        items.Add(Item(
            SetupCheckKind.Callback,
            await CallbackReasonAsync(connected, ct).ConfigureAwait(false)));

        items.Add(Warned(
            SetupCheckKind.MonitorNewItems,
            MonitorNewItemsReason(await BodyOfAsync(
                    () => instance.ReadHostSettingsAsync(ct), connected, ct)
                .ConfigureAwait(false))));

        return Reading(resolution.Address, items);
    }

    /// <summary>Why the instance's Monitor New Items setting warns, or null where it is on.</summary>
    /// <remarks>
    /// With it off, the instance adds the new scenes it finds for a monitored studio or performer
    /// unmonitored, so they never download.
    /// </remarks>
    internal static SetupFailureReason? MonitorNewItemsReason(string? hostSettings)
    {
        if (WhisparrPayloadReader.ObjectIn(hostSettings) is not { } settings
            || settings[MonitorNewItemsSetting] is not JsonValue setting
            || !setting.TryGetValue<bool>(out var monitorsNewItems))
        {
            return SetupFailureReason.MonitorNewItemsUnreadable;
        }

        return monitorsNewItems ? null : SetupFailureReason.MonitorNewItemsOff;
    }

    /// <summary>Why the instance's hard-link setting fails the check, or null where it links.</summary>
    /// <remarks>
    /// Without the setting on, every attached file is copied in full: the import mode that links is
    /// labelled a copy, copies when it cannot link, and reports no distinct outcome for it. An
    /// unreadable setting therefore fails, which is stricter than the instance's default; acting on
    /// a setting nobody read is how a silent full copy happens.
    /// </remarks>
    internal static SetupFailureReason? HardLinkReason(string? mediaManagement)
    {
        if (WhisparrPayloadReader.ObjectIn(mediaManagement) is not { } settings
            || settings[HardLinkSetting] is not JsonValue setting
            || !setting.TryGetValue<bool>(out var linksIntoPlace))
        {
            return SetupFailureReason.HardLinksUnreadable;
        }

        return linksIntoPlace ? null : SetupFailureReason.HardLinksOff;
    }

    /// <summary>Why the instance's naming settings fail the check, or null where it renames nothing.</summary>
    /// <remarks>
    /// With renaming on, the instance moves every file out of the folder this product named and into
    /// a format of its own, or fails the attach. Every member read has to answer: a body answering
    /// none of them fails rather than reading as an off nobody read.
    /// </remarks>
    internal static SetupFailureReason? RenamingReason(string? naming)
    {
        var settings = WhisparrPayloadReader.ObjectIn(naming);
        var renaming = false;
        foreach (var member in RenamingMembers)
        {
            if (settings?[member] is not JsonValue setting
                || !setting.TryGetValue<bool>(out var renames))
            {
                return SetupFailureReason.RenamingUnreadable;
            }

            renaming |= renames;
        }

        return renaming ? SetupFailureReason.RenamingOn : null;
    }

    private async Task<SetupFailureReason?> ConnectionReasonAsync(
        WhisparrBinding binding, CancellationToken ct)
    {
        var tested = await tester
            .TestAsync(binding.BaseAddress.ToString(), binding.ApiKey, ct)
            .ConfigureAwait(false);

        return tested.Kind switch
        {
            ConnectionFailureKind.Connected => null,
            ConnectionFailureKind.NotConfigured => SetupFailureReason.NotConfigured,
            ConnectionFailureKind.Unreachable => SetupFailureReason.Unreachable,
            ConnectionFailureKind.KeyRejected => SetupFailureReason.KeyRejected,
            ConnectionFailureKind.NotTheWhisparrApi => SetupFailureReason.NotWhisparr,
            _ => SetupFailureReason.VersionNotManaged,
        };
    }

    // Without a server and its key, an import reaches Cove with no metadata merged into it, and no
    // provider catalogue can be read.
    private async Task<SetupFailureReason?> MetadataServerReasonAsync(
        MetadataSource source, CancellationToken ct)
    {
        var stored = await whisparr.Options.LoadAsync(ct).ConfigureAwait(false);
        return providers.Resolve(source, stored.MetadataProviderEndpoints) is null
            ? SetupFailureReason.NoMetadataServer
            : null;
    }

    private async Task<SetupFailureReason?> CallbackReasonAsync(
        WhisparrBinding binding, CancellationToken ct)
    {
        RegistrationStatus status;
        try
        {
            status = (await notifications.ReadAsync(binding, ct).ConfigureAwait(false)).Status;
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.SetupReadContained(
                whisparr.Log, WhisparrSyncLog.Classify(failure), binding.BaseAddress.Host);
            return SetupFailureReason.RegistrationUnreadable;
        }

        if (status is RegistrationStatus.NotCheckedYet)
        {
            return SetupFailureReason.RegistrationUnreadable;
        }

        // Recorded where the import webhook section reads it, so the section and this check state the
        // same answer. Withheld where a save moved the address while the instance was being asked.
        await ConnectionTester.FoldCheckingAddressAsync(
            gate,
            whisparr.Options,
            whisparr.Credentials,
            binding.BaseAddress.ToString(),
            (stored, stillThere) => stillThere
                ? stored with
                {
                    Connection = (stored.Connection ?? new WhisparrSyncConnection())
                        with
                    { CallbackRegistration = status },
                }
                : stored,
            ct).ConfigureAwait(false);

        return status is RegistrationStatus.Registered ? null : SetupFailureReason.NotRegistered;
    }

    // Null where no answer arrived. The readers above refuse on null as on any unreadable body.
    private async Task<string?> BodyOfAsync(
        Func<Task<WhisparrResponse>> read, WhisparrBinding binding, CancellationToken ct)
    {
        try
        {
            return (await read().ConfigureAwait(false)).Body;
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            WhisparrSyncLog.SetupReadContained(
                whisparr.Log, WhisparrSyncLog.Classify(failure), binding.BaseAddress.Host);
            return null;
        }
    }

    private SetupReading Reading(Uri? address, IReadOnlyList<SetupCheckItem> items)
        => new(
            address?.ToString(),
            new SetupCheckView(
                items.All(item => item.State is SetupCheckState.Passed or SetupCheckState.Warning),
                clock.GetUtcNow(),
                items));

    internal static SetupCheckItem Item(SetupCheckKind kind, SetupFailureReason? reason)
        => new(
            kind,
            reason is null ? SetupCheckState.Passed : SetupCheckState.Failed,
            null,
            reason,
            null);

    private static SetupCheckItem Warned(SetupCheckKind kind, SetupFailureReason? reason)
        => new(
            kind,
            reason is null ? SetupCheckState.Passed : SetupCheckState.Warning,
            null,
            reason,
            null);

    private static SetupCheckItem NotRun(SetupCheckKind kind)
        => new(kind, SetupCheckState.NotRun, null, null, null);
}
