using System.Diagnostics;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>
/// Maps between the stored settings and the shapes the settings page reads and writes.
/// </summary>
/// <remarks>
/// No API key passes through here. The outward projection is told only whether one exists, and the
/// inward mapping hands the submitted field straight to the port's own rule.
/// </remarks>
public static class SettingsProjector
{
    /// <summary>The settings page's view of <paramref name="options"/>.</summary>
    /// <remarks>
    /// The address comes from the credential row rather than the blob, because that is where an
    /// outbound request reads it. The page then names the instance a request would reach.
    /// </remarks>
    public static WhisparrSyncSettingsView ToView(
        WhisparrSyncOptions options, WhisparrStoredConnection? stored)
    {
        ArgumentNullException.ThrowIfNull(options);

        return new WhisparrSyncSettingsView(
            ViewOf(options.Connection, stored),
            options.UpgradeBehavior,
            options.WhisparrWebAddress,
            options.LinkAfterScan is not null,
            options.PerformersInWhisparr,
            ChosenAt(options.Connection, stored?.Address) is { } profile
                ? new QualityProfileChoice(profile.Id, profile.Name)
                : null);
    }

    /// <summary>
    /// The quality profile the reader chose in the Whisparr at <paramref name="address"/>.
    /// </summary>
    /// <remarks>
    /// Null where none was chosen, and where the stored one was chosen in another Whisparr.
    /// </remarks>
    internal static ChosenQualityProfile? ChosenAt(WhisparrSyncConnection? connection, string? address)
        => connection?.ChosenQualityProfile is { } chosen
            && WhisparrBinding.IsSameAddress(chosen.Address, address)
                ? chosen
                : null;

    /// <summary>
    /// Whether <paramref name="request"/> carries a quality profile that was chosen from the list of
    /// another Whisparr than the one this save leaves stored.
    /// </summary>
    internal static bool ChoosesFromAnotherWhisparr(
        WhisparrSyncSettingsSaveRequest request, string? addressBefore)
        => request.QualityProfile is not null
            && !WhisparrBinding.IsSameAddress(
                request.QualityProfileAddress, AddressFor(request.Connection, addressBefore));

    /// <summary>
    /// <paramref name="stored"/> with <paramref name="request"/> applied.
    /// </summary>
    /// <remarks>
    /// A connection whose address moves loses its recorded version, the instant it last answered and
    /// the chosen quality profile, because all of them described a different instance.
    /// A save that leaves the address where it points keeps them. An omitted upgrade behaviour leaves
    /// the stored one, so the connection form can save without restating a setting it does not show.
    /// Turning linking after a scan on stamps <paramref name="now"/>, so only files Cove adds from
    /// then on are linked. A save that leaves it on keeps the stored instant, and turning it off
    /// forgets it.
    /// </remarks>
    public static WhisparrSyncOptions Apply(
        WhisparrSyncOptions stored,
        WhisparrSyncSettingsSaveRequest request,
        string? addressBefore,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(request);

        return stored with
        {
            Connection = ApplyToConnection(stored.Connection, request, addressBefore, now),
            UpgradeBehavior = request.UpgradeBehavior ?? stored.UpgradeBehavior,
            WhisparrWebAddress = request.WebAddress is { } web
                ? WhisparrBinding.NormaliseAddress(web)
                : stored.WhisparrWebAddress,
            LinkAfterScan = request.LinkAfterScan switch
            {
                true => stored.LinkAfterScan ?? new LinkAfterScanMark { AddedAtUtc = now, FileId = int.MaxValue },
                false => null,
                null => stored.LinkAfterScan,
            },
            PerformersInWhisparr = request.PerformersInWhisparr ?? stored.PerformersInWhisparr,
        };
    }

    /// <summary>The address this save leaves stored, normalised as the row holds it.</summary>
    /// <remarks>
    /// A save that omits the connection keeps the address already stored, which is why the stored
    /// one is passed in rather than read as an empty string.
    /// </remarks>
    public static string AddressFor(
        WhisparrSyncConnectionSaveRequest? save, string? storedAddress)
        => save is null
            ? storedAddress ?? ""
            : WhisparrBinding.NormaliseAddress(save.Address);

    /// <summary>The key write <paramref name="save"/> asks for.</summary>
    /// <remarks>
    /// An omitted connection and an omitted signal both keep the stored key. A replacement is handed
    /// to <see cref="CredentialWrite.FromSubmitted"/>, so the rule that a submitted blank keeps the
    /// stored key stays in one place.
    /// <para>
    /// A key is kept for the address it was entered for only. Kept beside another address, it would be
    /// sent there by the next request, and a caller who cannot read the key could name that address.
    /// </para>
    /// </remarks>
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

    // A row exists once either column is held, so a key with no address still reports a key.
    private static WhisparrSyncConnectionSettingsView ViewOf(
        WhisparrSyncConnection? connection, WhisparrStoredConnection? stored)
        => new(
            stored?.Address ?? "",
            !string.IsNullOrEmpty(stored?.ApiKey),
            connection?.RecordedVersion,
            connection?.LastReachableAtUtc);

    // What the record describes is whichever instance the credential row named when it was written,
    // so the address before this save is what decides whether it still describes one.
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

        // A save that names the connection leaves a record for it. A new record carries the import
        // history mark at the save, so the first catch-up pass reads back to the moment Cove
        // connected. Imports Cove held in between are taken in from there rather than skipped.
        var connected = new WhisparrSyncConnection { BackstopWatermarkUtc = now };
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
