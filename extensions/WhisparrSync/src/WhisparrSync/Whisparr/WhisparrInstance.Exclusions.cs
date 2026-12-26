using System.Globalization;
using System.Text.Json.Nodes;
using WhisparrApi = Whisparr5.Net.Api;

namespace WhisparrSync.Whisparr;

// The scenes this instance has been told never to acquire. A batch reads the whole list, consumed
// row by row and dropped. One scene is asked for by its identifier.
internal sealed partial class WhisparrInstance
{
    // The reasons Whisparr writes on the row it makes when it turns down a scene for its release date.
    private static bool IsDateGate(string? reason)
        => reason is "studioAfterDate" or "performerAfterDate";

    /// <summary>
    /// Excludes the scene <paramref name="foreignId"/> names, under <paramref name="title"/> in the
    /// instance's exclusion list.
    /// </summary>
    /// <remarks>
    /// Governs what a later catalogue addition takes and retracts nothing the instance already
    /// holds. Sent once, like every acting request, and it issues no search. A blank title names the
    /// row by the identifier.
    /// </remarks>
    public async Task<WhisparrAnswer> AddSceneExclusionAsync(
        string foreignId, string? title, CancellationToken ct)
        => await GeneratedSendAsync(
            (WhisparrApi.ImportListExclusionApi api) => api.PostExclusionsAsync(
                WhisparrBodyProjector.SceneExclusion(Named(foreignId), title), ct), ct)
            .ConfigureAwait(false);

    /// <summary>
    /// Turns the exclusion <paramref name="exclusionId"/> names, which the instance made itself, into
    /// one a person made.
    /// </summary>
    /// <remarks>
    /// The instance takes no second exclusion for a scene, so the row it holds is updated. The scene
    /// stays excluded throughout.
    /// </remarks>
    public async Task<WhisparrAnswer> TakeOverSceneExclusionAsync(
        int exclusionId, string foreignId, string? title, CancellationToken ct)
        => await GeneratedSendAsync(
            (WhisparrApi.ImportListExclusionApi api) => api.PutExclusionsByIdAsync(
                exclusionId.ToString(CultureInfo.InvariantCulture),
                WhisparrBodyProjector.PersonsSceneExclusion(exclusionId, Named(foreignId), title),
                ct), ct)
            .ConfigureAwait(false);

    /// <summary>Removes the exclusion <paramref name="exclusionId"/> names.</summary>
    /// <remarks>
    /// Addressed by the exclusion row's own identifier and not by the scene's foreign id, because
    /// that is what the removing route names. A caller reads the identifier off the instance's own
    /// exclusion list first.
    /// </remarks>
    public async Task<WhisparrAnswer> RemoveSceneExclusionAsync(int exclusionId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(exclusionId, 1);

        return await GeneratedSendAsync(
            (WhisparrApi.ImportListExclusionApi api) => api.DeleteExclusionsByIdAsync(exclusionId, ct), ct)
            .ConfigureAwait(false);
    }

    /// <summary>Which of <paramref name="providerSceneIds"/> the instance's user has excluded.</summary>
    /// <remarks>
    /// One request per call. The whole list is read as it arrives and each row is reduced to this
    /// question and dropped, so the answer is bounded by the caller's own set.
    /// <para>
    /// An answer that did not arrive whole, or could not be read, carries no value rather than a list
    /// excluding nothing. A partial answer is the case that makes the distinction necessary: every scene
    /// after the rows that arrived would otherwise be reported as one nobody excluded.
    /// </para>
    /// </remarks>
    // No row cap: one would stop part way and report the rest as not excluded, with nothing saying so.
    public async Task<WhisparrAnswer<IReadOnlySet<string>>> ReduceExclusionsAsync(
        IReadOnlyCollection<string> providerSceneIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(providerSceneIds);

        var asked = WhisparrPayloadReader.CallerSpellings(providerSceneIds);

        if (asked.Count == 0)
        {
            return new WhisparrAnswer<IReadOnlySet<string>>(
                WhisparrOutcome.Accepted, null, new HashSet<string>(StringComparer.Ordinal));
        }

        return await RowsAsync<IReadOnlySet<string>>(
            ExclusionsPath,
            async rows =>
            {
                var excluded = new HashSet<string>(StringComparer.Ordinal);
                await foreach (var row in rows.ConfigureAwait(false))
                {
                    if (WhisparrPayloadReader.Text(row, "foreignId") is { Length: > 0 } named
                        && asked.TryGetValue(named, out var asAsked))
                    {
                        excluded.Add(asAsked);
                    }
                }

                return excluded;
            },
            ExclusionsNotRead,
            ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The identifier of the exclusion naming <paramref name="foreignId"/>, or that the list names
    /// none.
    /// </summary>
    /// <remarks>
    /// The removing route addresses an exclusion by the exclusion row's own identifier, while the
    /// reduce above answers scene identifiers.
    /// <para>
    /// One request, filtered by the instance to the rows naming the scene, so its cost does not grow
    /// with the list. The instance matches the identifier exactly, as its own exclusion check does.
    /// </para>
    /// <para>
    /// A read that did not complete carries no value, which claims nothing about the instance. A list
    /// naming no exclusion is the instance stating an absence.
    /// </para>
    /// </remarks>
    // The instance filters this route on the stash id key, matched exactly against each row's
    // foreign id in whichever source it reads, and answers a one-row array or an empty one. Its own
    // exclusion check matches exactly too, so no other spelling would stop an add.
    public async Task<WhisparrAnswer<SceneExclusionLookup>> FindSceneExclusionAsync(
        string foreignId, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(foreignId);

        var answered = await GeneratedReadAsync(
                (WhisparrApi.ImportListExclusionApi api) => api.GetExclusionsAsync(
                    stashId: Named(foreignId), cancellationToken: ct),
                ct)
            .ConfigureAwait(false);
        var found = answered.Read(ExclusionIn);
        if (found is { StatusCode: { } status, Value: null })
        {
            ExclusionsNotRead($"answered {status} with no list it could read");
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

    private void ExclusionsNotRead(string failure)
        => WhisparrSyncLog.ExclusionsReadContained(log, failure, binding.BaseAddress.Host);
}
