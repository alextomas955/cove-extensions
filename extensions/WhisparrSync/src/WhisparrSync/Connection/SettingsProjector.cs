using System.Diagnostics;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

internal static class SettingsProjector
{
    /// <summary>
    /// The address comes from the credential row, because a request reads it there.
    /// </summary>
    public static WhisparrSyncSettingsView ToView(
        WhisparrSyncOptions options, WhisparrStoredConnection? stored)
        => new WhisparrSyncSettingsView(
            ViewOf(options.Connection, stored),
            options.UpgradeBehavior,
            options.DeletedFileBehavior,
            options.WhisparrWebAddress,
            options.NewVideoBehavior,
            options.PerformersInWhisparr,
            ChosenAt(options.Connection, stored?.Address) is { } profile
                ? new QualityProfileChoice(profile.Id, profile.Name)
                : null);

    /// <summary>
    /// Null where none was chosen, and where the stored one was chosen in another Whisparr.
    /// </summary>
    internal static ChosenQualityProfile? ChosenAt(WhisparrSyncConnection? connection, string? address)
        => connection?.ChosenQualityProfile is { } chosen
            && WhisparrBinding.IsSameAddress(chosen.Address, address)
                ? chosen
                : null;

    /// <summary>
    /// Whether the quality profile was chosen from the list of another Whisparr than the one this
    /// save leaves stored.
    /// </summary>
    internal static bool ChoosesFromAnotherWhisparr(
        WhisparrSyncSettingsSaveRequest request, string? addressBefore)
        => request.QualityProfile is not null
            && !WhisparrBinding.IsSameAddress(
                request.QualityProfileAddress, AddressFor(request.Connection, addressBefore));

    /// <summary><paramref name="stored"/> with <paramref name="request"/> applied.</summary>
    /// <remarks>
    /// A save that moves the address drops the recorded version, the instant Whisparr last answered
    /// and the chosen quality profile, because they describe another Whisparr. It keeps the record of
    /// a pause, because the address can be a new one of the same Whisparr. Turning the work for new videos
    /// on stamps <paramref name="now"/>, so only files Cove adds from then on are linked. A save that
    /// leaves it on keeps the stored instant.
    /// </remarks>
    public static WhisparrSyncOptions Apply(
        WhisparrSyncOptions stored,
        WhisparrSyncSettingsSaveRequest request,
        string? addressBefore,
        DateTimeOffset now)
        => stored with
        {
            Connection = ApplyToConnection(stored.Connection, request, addressBefore, now),
            UpgradeBehavior = request.UpgradeBehavior ?? stored.UpgradeBehavior,
            DeletedFileBehavior = request.DeletedFileBehavior ?? stored.DeletedFileBehavior,
            WhisparrWebAddress = request.WebAddress is { } web
                ? WhisparrBinding.NormaliseAddress(web)
                : stored.WhisparrWebAddress,
            LinkAfterScan = request.NewVideoBehavior switch
            {
                null => stored.LinkAfterScan,
                NewVideoBehavior.DoNothing => null,
                NewVideoBehavior.Link => MarkOf(stored, now) with { AddsMissing = false },
                NewVideoBehavior.AddAndLink => MarkOf(stored, now) with { AddsMissing = true },
                _ => throw new UnreachableException(),
            },
            PerformersInWhisparr = request.PerformersInWhisparr ?? stored.PerformersInWhisparr,
        };

    private static LinkAfterScanMark MarkOf(WhisparrSyncOptions stored, DateTimeOffset now)
        => stored.LinkAfterScan ?? LinkAfterScanMark.TurnedOnAt(now);

    /// <summary>
    /// Normalised as the row holds it. A save that omits the connection keeps the stored address.
    /// </summary>
    public static string AddressFor(
        WhisparrSyncConnectionSaveRequest? save, string? storedAddress)
        => save is null
            ? storedAddress ?? ""
            : WhisparrBinding.NormaliseAddress(save.Address);

    /// <summary>
    /// An omitted connection and an omitted signal both keep the stored key, but only for the
    /// address it was entered for. Otherwise a caller who cannot read the key could name an address
    /// and have it sent there.
    /// </summary>
    public static CredentialWrite CredentialWriteFor(
        WhisparrSyncConnectionSaveRequest? save, string? storedAddress)
    {
        var write = save?.KeyWrite switch
        {
            KeyWriteSignal.Replace => CredentialWrite.FromSubmitted(save.ApiKey),
            KeyWriteSignal.Clear => CredentialWrite.Clear,
            KeyWriteSignal.Keep or null => CredentialWrite.Keep,
            _ => throw new UnreachableException(),
        };

        return write == CredentialWrite.Keep
            && !WhisparrBinding.IsSameAddress(storedAddress, AddressFor(save, storedAddress))
                ? CredentialWrite.Clear
                : write;
    }

    // The row can hold a key with no address.
    private static WhisparrSyncConnectionSettingsView ViewOf(
        WhisparrSyncConnection? connection, WhisparrStoredConnection? stored)
        => new(
            stored?.Address ?? "",
            !string.IsNullOrEmpty(stored?.ApiKey),
            connection?.RecordedVersion,
            connection?.LastReachableAtUtc);

    private static WhisparrSyncConnection? ApplyToConnection(
        WhisparrSyncConnection? stored,
        WhisparrSyncSettingsSaveRequest request,
        string? addressBefore,
        DateTimeOffset now)
    {
        if (request is { Connection: null, QualityProfile: null })
        {
            return stored;
        }

        // A new record starts the import history mark at this save, so the first catch-up pass
        // reads back to the moment Cove connected and takes in the imports since.
        var connected = WhisparrSyncConnection.MadeAt(now) with
        {
            DownloadsTurnedOff = stored?.DownloadsTurnedOff,
        };
        var address = AddressFor(request.Connection, addressBefore);
        var kept = WhisparrBinding.IsSameAddress(addressBefore, address) ? stored ?? connected : connected;
        return kept with
        {
            ChosenQualityProfile = ApplyToChosen(ChosenAt(kept, address), request, addressBefore),
        };
    }

    private static ChosenQualityProfile? ApplyToChosen(
        ChosenQualityProfile? stored, WhisparrSyncSettingsSaveRequest request, string? addressBefore)
    {
        if (request.QualityProfile is not { } profile
            || ChoosesFromAnotherWhisparr(request, addressBefore))
        {
            return stored;
        }

        return profile.Id < 1
            ? null
            : new ChosenQualityProfile
            {
                Address = AddressFor(request.Connection, addressBefore),
                Id = profile.Id,
                Name = profile.Name,
            };
    }
}
