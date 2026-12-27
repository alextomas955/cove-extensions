using System.Diagnostics;
using WhisparrSync.Addressing;
using WhisparrSync.Api;
using WhisparrSync.Callback;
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
    WhisparrTargets targets,
    ConnectionTester tester,
    LibraryPathCheck libraryPaths,
    ImportWebhook webhook,
    ProviderEndpointPort providers,
    OptionsWriter options,
    TimeProvider clock)
{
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

    public async Task<SetupReading> RunAsync(
        OutboundResolution resolution, bool renamerActive, CancellationToken ct)
    {
        var items = new List<SetupCheckItem>();
        var connection = resolution.Binding is { } binding
            ? await ConnectionReasonAsync(binding, ct).ConfigureAwait(false)
            : SetupFailureReason.NotConfigured;
        items.Add(Item(SetupCheckKind.Connection, connection));

        if (connection is not null || resolution.Binding is not { } connected)
        {
            items.AddRange(AfterTheConnection.Select(NotRun));
            return await ReadingAsync(items, null, null).ConfigureAwait(false);
        }

        var instance = targets.ClientFor(connected);
        var source = (await targets.ReadSourceAgainAsync(instance, ct).ConfigureAwait(false)).Value;
        items.Add(Item(
            SetupCheckKind.MetadataSource, source is null ? SetupFailureReason.SourceUnread : null));
        items.Add(source is { } read
            ? Warned(SetupCheckKind.MetadataServer, MetadataServerReason(read))
            : NotRun(SetupCheckKind.MetadataServer));

        var roots = await libraryPaths.ReadAsync(instance, ct).ConfigureAwait(false);
        items.AddRange(roots.Items);

        // Recorded where the folder section reads it, because a run, which records the same
        // refusals, cannot start while a root fails. Without this the section never offers the path.
        if (roots.Refused is { } refused)
        {
            await OutboundRefusalProjector.ReplaceAsync(options, refused, roots.Agreed, ct).ConfigureAwait(false);
        }

        var naming = (await instance.ReadNamingSettingsAsync(ct).ConfigureAwait(false)).Value;
        var mediaManagement = (await instance.ReadMediaManagementAsync(ct).ConfigureAwait(false)).Value;

        // With the automatic rename of folders on, each refresh of a scene moves its file to the folder
        // the instance composes, which takes a linked name out of the folder this product made for it.
        // It does so with both naming flags off.
        items.Add(FlagReason(
                mediaManagement?.RenamesFolders,
                wanted: false,
                SetupFailureReason.RenameFoldersOn,
                SetupFailureReason.RenameFoldersUnreadable) is { } movesFiles
            ? Item(SetupCheckKind.Renaming, movesFiles)
            : Warned(SetupCheckKind.Renaming, RenamingReason(renamerActive, naming)));

        // Without hard links every attached file is copied in full: the import mode that links is
        // labelled a copy, copies when it cannot link, and reports no distinct outcome for it.
        items.Add(Item(
            SetupCheckKind.HardLinks,
            FlagReason(
                mediaManagement?.LinksIntoPlace,
                wanted: true,
                SetupFailureReason.HardLinksOff,
                SetupFailureReason.HardLinksUnreadable)));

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
            await CallbackReasonAsync(instance, ct).ConfigureAwait(false)));

        // With Monitor New Items off, the instance adds the new scenes it finds for a monitored studio or
        // performer unmonitored, so they never download.
        items.Add(Warned(
            SetupCheckKind.MonitorNewItems,
            FlagReason(
                (await instance.ReadMonitorsNewItemsAsync(ct).ConfigureAwait(false)).Value,
                wanted: true,
                SetupFailureReason.MonitorNewItemsOff,
                SetupFailureReason.MonitorNewItemsUnreadable)));

        return await ReadingAsync(items, naming, mediaManagement).ConfigureAwait(false);

        async Task<SetupReading> ReadingAsync(
            IReadOnlyList<SetupCheckItem> read, RenamingFlags? naming, MediaManagementSettings? mediaManagement)
        {
            var stored = await options.LoadAsync(ct).ConfigureAwait(false);
            return new SetupReading(
                resolution.Address?.ToString(),
                new SetupCheckView(
                    read.All(item => item.State is SetupCheckState.Passed or SetupCheckState.Warning),
                    clock.GetUtcNow(),
                    read,
                    WhisparrRenamingView.From(
                        renamerActive,
                        stored.Connection?.RenamingTurnedOff,
                        naming,
                        mediaManagement is { RenamesFolders: true }),
                    SelectionInput.MaxEntityIdsPerRequest,
                    SelectionInput.MaxSceneSearchIdsPerRequest));
        }
    }

    // Null where the setting is as wanted. One that could not be read is a reason of its own, which is
    // stricter than the instance's defaults: acting on a setting nobody read is how a silent full copy
    // of the library happens.
    private static SetupFailureReason? FlagReason(
        bool? read, bool wanted, SetupFailureReason otherwise, SetupFailureReason unread)
        => read switch
        {
            null => unread,
            { } flag when flag == wanted => null,
            _ => otherwise,
        };

    /// <summary>
    /// Why the instance's naming settings warn, or null where they may stay as they are.
    /// </summary>
    /// <remarks>
    /// The two flags decide only the name the instance gives a file it downloads. They move no file
    /// and touch no name this product made, so they matter only beside Renamer, which names the same
    /// files. The instance's naming is turned off while Renamer is active, so a flag still on here is
    /// one that was not turned off.
    /// </remarks>
    private static SetupFailureReason? RenamingReason(bool renamerActive, RenamingFlags? naming)
        => renamerActive
            ? naming switch
            {
                null => SetupFailureReason.RenamingUnreadable,
                { Any: true } => SetupFailureReason.RenamingOn,
                _ => null,
            }
            : null;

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
            ConnectionFailureKind.NotWhisparr => SetupFailureReason.NotWhisparr,
            ConnectionFailureKind.VersionNotManaged => SetupFailureReason.VersionNotManaged,
            _ => throw new UnreachableException(),
        };
    }

    // Without a server and its key, an import reaches Cove with no metadata merged into it, and no
    // provider catalogue can be read.
    private SetupFailureReason? MetadataServerReason(MetadataSource source)
        => providers.Resolve(source) is null ? SetupFailureReason.NoMetadataServer : null;

    private async Task<SetupFailureReason?> CallbackReasonAsync(
        WhisparrInstance instance, CancellationToken ct)
    {
        var status = (await webhook.ReadAsync(instance, ct).ConfigureAwait(false)).Status;
        if (status is RegistrationStatus.NotCheckedYet)
        {
            return SetupFailureReason.RegistrationUnreadable;
        }

        // Recorded where the import webhook section reads it, so the section and this check state the
        // same answer. Withheld where a save moved the address while the instance was being asked.
        await options.MutateCheckingAddressAsync(
            instance.Binding.BaseAddress.ToString(),
            (stored, stillThere) => stillThere
                ? stored with
                {
                    Connection = stored.ConnectionOrNew(clock.GetUtcNow()) with { CallbackRegistration = status },
                }
                : stored,
            ct).ConfigureAwait(false);

        return status is RegistrationStatus.Registered ? null : SetupFailureReason.NotRegistered;
    }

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
