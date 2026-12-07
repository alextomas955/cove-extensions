using System.Globalization;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Connection;

/// <summary>What a status document says about the version that answered.</summary>
/// <remarks><c>Managed</c> is whether this product manages that version.</remarks>
public sealed record VersionReading(string? Version, string? Branch, bool Managed);

/// <summary>Decides whether a status document came from a Whisparr version this product manages.</summary>
/// <remarks>
/// The decision is the <c>version</c> major and nothing else. The branch is reported as the instance
/// sent it and decides nothing.
/// </remarks>
public static class VersionDetector
{
    internal const int ManagedMajor = 5;

    public static VersionReading Read(WhisparrStatusDocument? document)
        => document is null
            ? new VersionReading(null, null, false)
            : new VersionReading(
                document.Version, document.Branch, MajorOf(document.Version) == ManagedMajor);

    private static int? MajorOf(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return null;
        }

        var major = version.Split('.', 2)[0];
        return int.TryParse(major, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }
}
