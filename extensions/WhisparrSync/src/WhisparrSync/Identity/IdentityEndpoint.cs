using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using WhisparrSync.Options;

namespace WhisparrSync.Identity;

/// <summary>A metadata source a scene's identity can be read from.</summary>
/// <remarks>
/// A connected instance reads its scenes from exactly one of these, and every identifier it holds was
/// issued by that one. An identifier from the other source names nothing on it.
/// </remarks>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum MetadataSource
{
    StashDb,
    ThePornDb,
}

// Which endpoint spelling an identity row is written under. The host dedupes those rows by exact
// string while resolving an endpoint to a source on the registrable domain, so a stamp under a
// second spelling of one source gains a row on the next merge and no constraint prevents it. The
// configured spelling therefore wins where the host has one; otherwise the standard address below.
// A row already written stays where it is: changing the answer later is a data fix, not a code
// change.
internal static class IdentityEndpoint
{
    internal const string StashDb = "https://stashdb.org/graphql";

    internal const string ThePornDb = "https://theporndb.net/graphql";

    internal static string Resolve(
        MetadataSource source,
        MetadataProviderEndpoints preferred,
        IReadOnlyList<string> configured)
    {
        ArgumentNullException.ThrowIfNull(preferred);
        ArgumentNullException.ThrowIfNull(configured);

        var wanted = PreferredFor(source, preferred);
        return configured.FirstOrDefault(spelling => EndpointMatchGuard.SameSource(spelling, wanted))
            ?? wanted;
    }

    internal static string PreferredFor(MetadataSource source, MetadataProviderEndpoints preferred)
    {
        ArgumentNullException.ThrowIfNull(preferred);

        var chosen = source switch
        {
            MetadataSource.StashDb => preferred.StashDb,
            _ => preferred.ThePornDb,
        };

        return string.IsNullOrWhiteSpace(chosen) ? StandardFor(source) : chosen.Trim();
    }

    // The endpoint spelling an identity row has to share a source with to name a scene in this one.
    internal static async Task<string> NamespacedAsync(
        OptionsStore options, MetadataSource source, CancellationToken ct)
    {
        var stored = await options.LoadAsync(ct).ConfigureAwait(false);
        return PreferredFor(source, stored.MetadataProviderEndpoints);
    }

    // A row under another source's namespace names nothing on the instance, and a blank identifier
    // names nothing anywhere.
    internal static bool Offers(string endpoint, string? remoteId, string namespaced)
        => EndpointMatchGuard.SameSource(endpoint, namespaced)
            && !string.IsNullOrWhiteSpace(remoteId);

    private static string StandardFor(MetadataSource source)
        => source == MetadataSource.StashDb ? StashDb : ThePornDb;
}
