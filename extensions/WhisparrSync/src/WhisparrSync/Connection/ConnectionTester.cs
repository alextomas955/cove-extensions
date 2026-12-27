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

        WhisparrAnswer<StatusReading> answered;
        try
        {
            answered = await transport
                .ReadStatusAsync(new WhisparrBinding(baseAddress, apiKey), ct).ConfigureAwait(false);
        }
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            // The caller turns this into an answer for the user, so nothing here rethrows and the
            // swallowed failure emits exactly one line.
            WhisparrSyncLog.ConnectionTestProducedNoResponse(
                logger, WhisparrSyncLog.Classify(failure), baseAddress.Host);
            answered = new WhisparrAnswer<StatusReading>(WhisparrOutcome.NoAnswer, null, null);
        }

        return Describe(answered, baseAddress);
    }

    private static ConnectionTestView Describe(WhisparrAnswer<StatusReading> answered, Uri baseAddress)
    {
        var document = answered.Value?.Document;
        var otherApplication = ConnectionFailureClassifier.OtherApplication(document);

        // Nothing between the response buffer's ceiling and this projection bounds what the answering
        // instance sent, so every echoed string is shortened here.
        return new ConnectionTestView(
            ConnectionFailureClassifier.Classify(answered),
            BoundedText.Shorten(document?.Version, WhisparrSyncConnection.RecordedVersionMaxLength),
            BoundedText.Shorten(otherApplication, ReportedNameMaxLength),
            baseAddress.ToString());
    }
}
