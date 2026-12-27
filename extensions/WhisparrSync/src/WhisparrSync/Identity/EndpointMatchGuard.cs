namespace WhisparrSync.Identity;

/// <summary>Whether two metadata endpoints name the same source, by Cove's own rule.</summary>
/// <remarks>
/// Copied from Cove, whose rule is private. Comparing the two strings instead would miss an
/// identity Cove sees, and write a second row for a source that already has one.
/// <para>
/// Cove reduces a host name to its last two labels, which is wrong for a public suffix of several
/// labels. That is kept, because a more correct rule here would disagree with Cove.
/// </para>
/// </remarks>
internal static class EndpointMatchGuard
{
    public static bool SameSource(string? a, string? b)
    {
        if (string.Equals(Normalise(a), Normalise(b), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var domainA = RegistrableDomain(a);
        return domainA.Length > 0
            && string.Equals(domainA, RegistrableDomain(b), StringComparison.OrdinalIgnoreCase);
    }

    internal static string Normalise(string? endpoint)
        => endpoint?.Trim().TrimEnd('/') ?? string.Empty;

    // Blank where there is no host. An input that is not an absolute URL is retried with a scheme,
    // so a bare host name is read too.
    internal static string RegistrableDomain(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return string.Empty;
        }

        var trimmed = endpoint.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
        {
            Uri.TryCreate("https://" + trimmed, UriKind.Absolute, out uri);
        }

        var host = uri?.Host;
        if (string.IsNullOrEmpty(host))
        {
            return string.Empty;
        }

        var labels = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
        return labels.Length <= 2 ? host : $"{labels[^2]}.{labels[^1]}";
    }
}
