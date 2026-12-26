using System.Globalization;
using Cove.Extensions.Shared;
using Cove.Plugins;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Identity;
using WhisparrSync.Providers;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Library;

// Resolved at run start, not at enqueue: which instance is connected is a setting a person edits.
// Instance is the address the count is held under; Source is the metadata source the library's
// identifiers are read in, and Endpoint the Remote ID endpoint spelling that source is read under.
internal sealed record SyncPreviewAiming(
    string Instance,
    MetadataSource Source,
    string Endpoint,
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

    // Runs as System: the job carries no principal, and Cove's filters answer an anonymous reader
    // zero rows and no error, so the library would read as empty. Nothing per scene is held, the
    // only collection alive being one batch bounded by ChunkSize. A batch the instance did not
    // answer throws and ends the count: the three numbers arrive together or not at all, one
    // missing reading as a zero. The failure is logged where it is caught: the host logs a count
    // job that fails, and a count taken after a library run logs its own.
    internal static Task<SyncPreviewView?> RunAsync(
        IExtensionServiceScopeFactory scopes,
        Func<IServiceProvider, CancellationToken, Task<SyncPreviewAiming?>> aiming,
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

            var identities = services.GetRequiredService<LibrarySceneIdentityPort>();
            var counted = await CompareScenesAsync(
                identities, aimed, services.GetRequiredService<TimeProvider>(), ct).ConfigureAwait(false);

            services.GetRequiredService<SyncPreviewCache>().Hold(aimed.Instance, counted);
            return counted;
        });
    }

    // Counts, never a list of scenes: the line must not grow with the library.
    internal static string SummaryOf(SyncPreviewView counted)
    {
        ArgumentNullException.ThrowIfNull(counted);

        var source = counted.Source == MetadataSource.StashDb
            ? StashDbCatalogue.ProviderName
            : ThePornDbCatalogue.ProviderName;
        var noFile = counted.WithNoFileRecorded == 0
            ? string.Empty
            : string.Create(
                CultureInfo.InvariantCulture, $" ({counted.WithNoFileRecorded:N0} with no file recorded)");

        return SummaryCounts.Figures(
                (counted.NotYetThere, "not yet in Whisparr"),
                (counted.AlreadyThere, "already in Whisparr" + noFile),
                (counted.Skipped, $"skipped with no {source} ID"))
            + ".";
    }

    private static async Task<SyncPreviewView> CompareScenesAsync(
        LibrarySceneIdentityPort identities,
        SyncPreviewAiming aimed,
        TimeProvider clock,
        CancellationToken ct)
    {
        var notYetThere = 0;
        var alreadyThere = 0;
        var withNoFileRecorded = 0;
        var batch = new List<string>(ChunkSize);

        try
        {
            await foreach (var identity in identities
                .SceneIdentities(aimed.Source, within: null, ct)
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
        catch (Exception failure) when (OutboundFailure.Contained(failure, ct))
        {
            throw new InvalidOperationException(
                "The count could not be finished, so no count was held.", failure);
        }

        return new SyncPreviewView(
            notYetThere,
            alreadyThere,
            (await identities.CountWithoutSourceIdAsync(aimed.Source, within: null, ct).ConfigureAwait(false)).Count,
            withNoFileRecorded,
            clock.GetUtcNow(),
            aimed.Source,
            aimed.Endpoint);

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
