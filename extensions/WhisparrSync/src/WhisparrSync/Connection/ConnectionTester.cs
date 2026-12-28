using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Diagnostics;
using WhisparrSync.Options;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

internal sealed class ConnectionTester(WhisparrTransport transport, ILogger<ConnectionTester> logger)
{
    // How much of the name the answering application gives itself is echoed back. The version uses
    // the stored version's bound instead, so the echoed and the recorded one cannot differ.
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

        // The answering application decides the length of both strings, so they are shortened here.
        return new ConnectionTestView(
            ConnectionFailureClassifier.Classify(answered),
            BoundedText.Shorten(document?.Version, WhisparrSyncConnection.RecordedVersionMaxLength),
            BoundedText.Shorten(otherApplication, ReportedNameMaxLength),
            baseAddress.ToString());
    }
}
