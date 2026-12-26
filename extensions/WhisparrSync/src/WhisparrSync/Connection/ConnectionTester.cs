using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>Tests one Whisparr address and key and reports what answered.</summary>
/// <remarks>
/// Holds no state between calls, so two tests running at once each describe their own address.
/// </remarks>
internal sealed class ConnectionTester(WhisparrTransport transport, ILogger<ConnectionTester> logger)
{
    // How much of the name the answering application gives itself is echoed back. The version is bounded by the
    // stored reading's ceiling instead, so the echoed and the recorded version cannot differ.
    private const int ReportedNameMaxLength = 64;

    public async Task<ConnectionTestView> TestAsync(string? address, string? apiKey, CancellationToken ct)
    {
        if (!WhisparrBinding.TryReadConnection(address, apiKey, out var baseAddress))
        {
            return ConnectionTestView.NotConfigured(baseAddress?.ToString());
        }

        ConnectionObservation observation;
        try
        {
            var response = await transport
                .ReadStatusAsync(new WhisparrBinding(baseAddress, apiKey), ct).ConfigureAwait(false);
            observation = ConnectionObservation.Answered(
                response.StatusCode,
                response.Value?.ContentType,
                WhisparrStatusDocument.Parse(response.Value?.Body));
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

    private static ConnectionTestView Describe(ConnectionObservation observation, Uri baseAddress)
    {
        var kind = ConnectionFailureClassifier.Classify(observation);
        var otherApplication = ConnectionFailureClassifier.OtherApplication(observation.Document);

        // Nothing between the response buffer's ceiling and this projection bounds what the answering
        // instance sent, so every echoed string is shortened here.
        return new ConnectionTestView(
            kind,
            BoundedText.Shorten(observation.Document?.Version, WhisparrSyncConnection.RecordedVersionMaxLength),
            BoundedText.Shorten(otherApplication, ReportedNameMaxLength),
            baseAddress.ToString());
    }
}
