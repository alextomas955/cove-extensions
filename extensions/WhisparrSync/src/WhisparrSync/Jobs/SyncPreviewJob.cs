using System.Globalization;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Library;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Jobs;

// Resolved at run start, not at enqueue: which instance is connected is a setting a person edits.
// Instance is the address the count is held under; Source is the metadata source the library's
// identifiers are read in.
internal sealed record SyncPreviewAiming(
    string Instance,
    MetadataSource Source,
    Func<IReadOnlyList<string>, CancellationToken, Task<IReadOnlyDictionary<string, WhisparrHeldCard>>> Held);

/// <summary>
/// The count job's id, the batch size its comparison asks in, and the pass one count goes through.
/// </summary>
public static class SyncPreviewJob
{
    public const string JobId = "sync-preview";

    // Keeps a batch's worst-case answer inside WhisparrTransport.MaxResponseBytes, which the
    // transport refuses outright rather than truncating.
    internal const int ChunkSize = 1000;

    // What one answered entry costs. A constant so the bound above is arithmetic a test can
    // re-derive.
    internal const int MeasuredBytesPerHit = 2370;

    // Runs as System: the job carries no principal, and Cove's filters answer an anonymous reader
    // zero rows and no error, so the library would read as empty. Nothing per scene is held, the
    // only collection alive being one batch bounded by ChunkSize. A batch the instance did not
    // answer throws and ends the count: the three numbers arrive together or not at all, one
    // missing reading as a zero.
    internal static Task<SyncPreviewView?> RunAsync(
        IServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<SyncPreviewAiming?>> aiming,
        ILogger log,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(aiming);

        return RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            if (await aiming(services, ct).ConfigureAwait(false) is not { } aimed)
            {
                return null;
            }

            var identities = services.GetRequiredService<ILibrarySceneIdentityPort>();
            var counted = await CompareScenesAsync(identities, aimed, log, ct).ConfigureAwait(false);

            services.GetRequiredService<SyncPreviewCache>().Hold(aimed.Instance, counted);
            return counted;
        });
    }

    // Counts, never a list of scenes: the line must not grow with the library.
    internal static string SummaryOf(SyncPreviewView counted)
    {
        ArgumentNullException.ThrowIfNull(counted);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{counted.NotYetThere:N0} not yet in Whisparr, {counted.AlreadyThere:N0} already there "
                + $"with no file recorded for {counted.WithNoFileRecorded:N0} of them, "
                + $"{counted.Skipped:N0} carrying no metadata id.");
    }

    private static async Task<SyncPreviewView> CompareScenesAsync(
        ILibrarySceneIdentityPort identities,
        SyncPreviewAiming aimed,
        ILogger log,
        CancellationToken ct)
    {
        var notYetThere = 0;
        var alreadyThere = 0;
        var withNoFileRecorded = 0;
        var batch = new List<string>(ChunkSize);

        try
        {
            await foreach (var identity in identities
                .SceneIdentities(aimed.Source, ct)
                .WithCancellation(ct)
                .ConfigureAwait(false))
            {
                batch.Add(identity);
                if (batch.Count < ChunkSize)
                {
                    continue;
                }

                await AskAsync().ConfigureAwait(false);
            }

            if (batch.Count > 0)
            {
                await AskAsync().ConfigureAwait(false);
            }
        }
        // Ahead of the containment below, which names a shape a stop also arrives in: a stop read as
        // a count that did not finish would be reported as this product's own failure.
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception failure)
            when (failure is HttpRequestException or IOException or TaskCanceledException)
        {
            WhisparrSyncLog.SyncCountDidNotFinish(log, WhisparrSyncLog.Classify(failure));
            throw new InvalidOperationException(
                "The count could not be finished, so no count was held.", failure);
        }

        return new SyncPreviewView(
            notYetThere,
            alreadyThere,
            await identities.CountUnidentifiedAsync(aimed.Source, ct).ConfigureAwait(false),
            withNoFileRecorded,
            DateTimeOffset.UtcNow,
            aimed.Source);

        async Task AskAsync()
        {
            var answered = await aimed.Held(batch, ct).ConfigureAwait(false);

            // Each offered identifier is classified rather than the answered set counted: two
            // spellings of one source yield one identifier twice, and counting the answer's size
            // would put the second copy of a held scene in the not-yet-there column.
            var wasHeld = batch.Count(answered.ContainsKey);
            alreadyThere += wasHeld;
            notYetThere += batch.Count - wasHeld;

            // A held row carrying no file member reads as one recording no file: the instance
            // stating nothing is the same fact to a reader as it stating a no, and the other reading
            // would report a file it never claimed.
            withNoFileRecorded += batch.Count(
                id => answered.TryGetValue(id, out var held) && held.HasFile != true);
            batch.Clear();
        }
    }
}
