using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

/// <summary>
/// Whisparr's exclusion list, reduced to the scenes it was asked about. <c>Length</c> counts every
/// entry.
/// </summary>
internal sealed record ExclusionList(IReadOnlySet<string> Named, int Length);

internal sealed partial class WhisparrInstance
{
    // The reasons Whisparr writes on the row it makes when it turns down a scene for its release
    // date.
    private static bool IsDateGate(string? reason)
        => reason is "studioAfterDate" or "performerAfterDate";

    /// <summary>
    /// Governs what a later catalogue addition takes, and changes nothing Whisparr already holds. A
    /// blank title names the row by the identifier.
    /// </summary>
    public async Task<WhisparrAnswer> AddSceneExclusionAsync(
        string foreignId, string? title, WhisparrItemType itemType, CancellationToken ct)
        => await GeneratedSendAsync(
            (WhisparrApi.ImportListExclusionApi api) => api.PostExclusionsAsync(
                WhisparrBodyProjector.SceneExclusion(Named(foreignId), title, itemType), ct), ct, about: Exclusions)
            .ConfigureAwait(false);

    /// <summary>
    /// Turns an exclusion Whisparr made itself into one the user made. Whisparr takes no second
    /// exclusion for a scene, so the row it holds is updated and the scene stays excluded.
    /// </summary>
    public async Task<WhisparrAnswer> TakeOverSceneExclusionAsync(
        int exclusionId, string foreignId, string? title, WhisparrItemType itemType, CancellationToken ct)
        => await GeneratedSendAsync(
            (WhisparrApi.ImportListExclusionApi api) => api.PutExclusionsByIdAsync(
                exclusionId.ToString(CultureInfo.InvariantCulture),
                WhisparrBodyProjector.PersonsSceneExclusion(exclusionId, Named(foreignId), title, itemType),
                ct), ct, about: Exclusions)
            .ConfigureAwait(false);

    /// <summary>Named by the exclusion row's own identifier, not the scene's foreign id.</summary>
    public async Task<WhisparrAnswer> RemoveSceneExclusionAsync(int exclusionId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(exclusionId, 1);

        return await GeneratedSendAsync(
            (WhisparrApi.ImportListExclusionApi api) => api.DeleteExclusionsByIdAsync(exclusionId, ct),
            ct,
            about: Exclusions)
            .ConfigureAwait(false);
    }

    /// <summary>Which of <paramref name="providerSceneIds"/> the user has excluded in
    /// Whisparr.</summary>
    /// <remarks>
    /// An answer that did not arrive whole carries no value. A partial one would report every scene
    /// after the rows that arrived as not excluded.
    /// </remarks>
    // No row cap: one would report the rest as not excluded, with no error.
    public async Task<WhisparrAnswer<IReadOnlySet<string>>> ReduceExclusionsAsync(
        IReadOnlyCollection<string> providerSceneIds, CancellationToken ct)
    {
        if (providerSceneIds.Count == 0)
        {
            return new WhisparrAnswer<IReadOnlySet<string>>(
                WhisparrOutcome.Accepted, null, new HashSet<string>(StringComparer.Ordinal));
        }

        return (await ReadExclusionsAsync(providerSceneIds, ct).ConfigureAwait(false)).Read(list => list.Named);
    }

    /// <summary>The same with the length of the list, so it is read where no scene is asked about
    /// too.</summary>
    public Task<WhisparrAnswer<ExclusionList>> ReadExclusionsAsync(
        IReadOnlyCollection<string> providerSceneIds, CancellationToken ct)
    {
        var asked = WhisparrPayloadReader.CallerSpellings(providerSceneIds);
        return RowsAsync(
            ExclusionsPath,
            async rows =>
            {
                var excluded = new HashSet<string>(StringComparer.Ordinal);
                var length = 0;
                await foreach (var row in rows.WithCancellation(ct).ConfigureAwait(false))
                {
                    length++;
                    if (WhisparrPayloadReader.Text(row, "foreignId") is { Length: > 0 } named
                        && asked.TryGetValue(named, out var asAsked))
                    {
                        excluded.Add(asAsked);
                    }
                }

                return new ExclusionList(excluded, length);
            },
            RequestLost(Exclusions),
            ct);
    }

    /// <summary>
    /// Reads the exclusion row that names <paramref name="foreignId"/>, whose own identifier
    /// removes it. No value where the read did not complete. A list naming no exclusion is an
    /// answer.
    /// </summary>
    // Whisparr filters this route on the stash id key, matched exactly against each row's foreign
    // id in whichever source it reads. Its own exclusion check matches exactly too, so no other
    // spelling would stop an add.
    public async Task<WhisparrAnswer<SceneExclusionLookup>> FindSceneExclusionAsync(
        string foreignId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);

        var answered = await GeneratedReadAsync(
                (WhisparrApi.ImportListExclusionApi api) => api.GetExclusionsAsync(
                    stashId: Named(foreignId), cancellationToken: ct),
                ct,
                about: Exclusions)
            .ConfigureAwait(false);
        var found = answered.Read(ExclusionIn);
        if (found is { StatusCode: { } status, Value: null })
        {
            RequestLost(Exclusions)($"answered {status} with no list it could read");
        }

        return found;
    }

    // Every row names the scene, so one whose own identifier cannot be read is an exclusion that
    // cannot be addressed and not the absence of one.
    private static SceneExclusionLookup? ExclusionIn(string body)
    {
        if (WhisparrPayloadReader.ArrayIn(body) is not { } rows)
        {
            return null;
        }

        if (rows.Count == 0)
        {
            return SceneExclusionLookup.None;
        }

        foreach (var row in rows.OfType<JsonObject>())
        {
            if (WhisparrPayloadReader.PositiveId(row) is { } exclusionId)
            {
                return new SceneExclusionLookup(
                    exclusionId, IsDateGate(WhisparrPayloadReader.Text(row, "reason")));
            }
        }

        return null;
    }
}
