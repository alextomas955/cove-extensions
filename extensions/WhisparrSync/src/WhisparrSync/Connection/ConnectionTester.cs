using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>Tests one Whisparr address and key and reports what answered.</summary>
/// <remarks>
/// Holds no state between calls, so two tests running at once each describe their own address.
/// </remarks>
internal sealed class ConnectionTester(WhisparrTransport transport, ILogger<ConnectionTester> logger)
{
    // How much of a name the answering instance chose is echoed back. The version is bounded by the
    // stored reading's ceiling instead, so the echoed and the recorded version cannot differ.
    private const int ReportedNameMaxLength = 64;

    public async Task<ConnectionTestView> TestAsync(string? address, string? apiKey, CancellationToken ct)
    {
        if (!TryReadConnection(address, apiKey, out var baseAddress, out var missing))
        {
            return ConnectionTestView.NotConfigured(missing, baseAddress?.ToString());
        }

        ConnectionObservation observation;
        try
        {
            var response = await transport
                .ReadStatusAsync(new WhisparrBinding(baseAddress, apiKey), ct).ConfigureAwait(false);
            observation = ConnectionObservation.Answered(
                response.StatusCode,
                response.ContentType,
                WhisparrStatusDocument.Parse(response.Body));
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            // The caller turns this into an answer for the user, so nothing here rethrows and the
            // swallowed failure emits exactly one line.
            WhisparrSyncLog.ConnectionTestProducedNoResponse(
                logger, WhisparrSyncLog.Classify(failure), baseAddress.Host);
            observation = ConnectionObservation.TransportFailed();
        }

        return Describe(observation, baseAddress);
    }

    // Names the setting that is empty when the pair cannot be read. The address is examined first, so
    // a call supplying neither names the address. baseAddress is still set on a refusal the key
    // caused, so that refusal can echo the address it would have used.
    internal static bool TryReadConnection(
        string? address,
        [NotNullWhen(true)] string? apiKey,
        [NotNullWhen(true)] out Uri? baseAddress,
        out ConnectionSetting missing)
    {
        if (!WhisparrBinding.TryReadAddress(address, out baseAddress))
        {
            missing = ConnectionSetting.Address;
            return false;
        }

        missing = ConnectionSetting.ApiKey;
        return !string.IsNullOrWhiteSpace(apiKey);
    }

    // Strips surrounding space and trailing separators only. Nothing is added: an address with no
    // scheme is left without one, so it is refused rather than guessed at.
    internal static string NormaliseAddress(string? address)
        => (address ?? "").Trim().TrimEnd('/');

    // A trailing separator, letter case and a scheme's default port do not count as an edit, so none
    // of them discards a reading taken against the address before it. A binding holds its address
    // without the default port, and the stored text is as it was typed.
    internal static bool IsSameAddress(string? left, string? right)
        => string.Equals(Comparable(left), Comparable(right), StringComparison.OrdinalIgnoreCase);

    private static string Comparable(string? address)
        => NormaliseAddress(
            WhisparrBinding.TryReadAddress(address, out var read) ? read.ToString() : address);

    // Applies fold to the options the gate holds, telling it whether the stored connection still
    // names probedAddress. The address is read under the gate rather than before it: a save
    // committed while the caller's request was in flight may have moved it, and a reading taken
    // against the old address then describes an instance the row no longer names.
    internal static Task<WhisparrSyncOptions> FoldCheckingAddressAsync(
        OptionsWriteGate gate,
        OptionsStore options,
        CredentialPort credentials,
        string? probedAddress,
        Func<WhisparrSyncOptions, bool, WhisparrSyncOptions> fold,
        CancellationToken ct)
    {
        var stillThere = false;
        return gate.MutateAfterAsync(
            options,
            async (_, readCt) =>
            {
                var held = await credentials.ReadConnectionAsync(readCt).ConfigureAwait(false);
                stillThere = IsSameAddress(held?.Address, probedAddress);
            },
            stored => fold(stored, stillThere),
            ct);
    }

    private static ConnectionTestView Describe(ConnectionObservation observation, Uri baseAddress)
    {
        var kind = ConnectionFailureClassifier.Classify(observation);
        var reading = VersionDetector.Read(observation.Document);
        var otherApplication = ConnectionFailureClassifier.OtherApplication(observation.Document);

        // Nothing between the response buffer's ceiling and this projection bounds what the answering
        // instance sent, so every echoed string is shortened here.
        return new ConnectionTestView(
            kind,
            BoundedText.Shorten(reading.Version, WhisparrSyncConnection.RecordedVersionMaxLength),
            BoundedText.Shorten(reading.Branch, ReportedNameMaxLength),
            BoundedText.Shorten(otherApplication, ReportedNameMaxLength),
            baseAddress.ToString(),
            null);
    }
}
