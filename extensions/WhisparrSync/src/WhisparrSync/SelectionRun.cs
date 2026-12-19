using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Cove.Core.Interfaces;
using Cove.Extensions.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace WhisparrSync;

// The per-id loop a monitoring selection and a scene selection both run through.
internal static class SelectionRun
{
    /// <summary>The subset of a deduplicated selection the account that asked may read.</summary>
    /// <remarks>
    /// The per-entity work runs as System, because Cove's per-principal filters answer an anonymous
    /// reader with zero rows and no error, which on this path reports every entity as carrying no
    /// identity. So the caller's own reach is decided here, before the elevation buys anything, and
    /// against the principal the request carried rather than the ambient one.
    /// </remarks>
    internal delegate Task<IReadOnlyList<int>> AllowedSelection(
        IServiceProvider services, IReadOnlyList<int> coveIds, CancellationToken ct);

    // The per-id loop a deduplicated selection runs through, under System. An id outside the
    // caller's reach is answered with unreached and never acted on. Settle takes each answer and
    // says how its unit closes. Each refusal enum declares None first, as its zero, and None is the
    // one answer that carries no message onto its unit. Answers false where a stop ended the run
    // part way.
    [SuppressMessage("Major Code Smell", "S107:Methods should not have too many parameters",
        Justification = "Each parameter is a part the two selection runs differ in or hand through.")]
    internal static Task<bool> RunAsync<TRefusal>(
        IReadOnlyList<int> selected,
        IServiceScopeFactory scopes,
        AllowedSelection reach,
        Func<IServiceProvider, int, CancellationToken, Task<TRefusal>> act,
        TRefusal unreached,
        Func<int, TRefusal, JobUnitOutcome> settle,
        IJobProgress progress,
        CancellationToken ct)
        where TRefusal : struct, Enum
        => RunAsSystem.RunInSystemScopeAsync(scopes, async services =>
        {
            try
            {
                var allowed = await AllowedAsync(reach, services, selected, ct).ConfigureAwait(false);

                foreach (var coveId in selected)
                {
                    ct.ThrowIfCancellationRequested();

                    using var unit = progress.StartUnit(UnitOf(coveId));
                    var refusal = allowed.Contains(coveId)
                        ? await act(services, coveId, ct).ConfigureAwait(false)
                        : unreached;
                    unit.Complete(
                        settle(coveId, refusal),
                        refusal.Equals(default(TRefusal)) ? null : refusal.ToString());
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return false;
            }

            return true;
        });

    internal static async Task<HashSet<int>> AllowedAsync(
        AllowedSelection reach,
        IServiceProvider services,
        IReadOnlyList<int> selected,
        CancellationToken ct)
        => [.. await reach(services, selected, ct).ConfigureAwait(false)];

    internal static string UnitOf(int coveId) => coveId.ToString(CultureInfo.InvariantCulture);
}
