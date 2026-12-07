namespace WhisparrSync.Whisparr;

/// <summary>What an instance holds for one card.</summary>
/// <remarks>A null member is one the answering row carried no value for.</remarks>
public sealed record WhisparrHeldCard(bool? Monitored, bool? HasFile);

/// <summary>What one batch read established about the identifiers it was asked about.</summary>
/// <remarks>
/// <paramref name="Held"/> names only the identifiers the instance answered a row for, spelled as
/// the caller asked them. An identifier in neither member is the instance stating it holds none.
/// <para>
/// <paramref name="NotAnswered"/> names the identifiers this read could not speak for at all, which
/// is not the same as an absence: an absence is the instance stating it holds none, and an answer
/// that could not be read states nothing. A caller asks about those one at a time instead.
/// </para>
/// </remarks>
public sealed record WhisparrHeldCards(
    IReadOnlyDictionary<string, WhisparrHeldCard> Held,
    IReadOnlySet<string> NotAnswered)
{
    /// <summary>Nothing was asked, so nothing is held and nothing is left unanswered.</summary>
    public static WhisparrHeldCards Empty { get; } = new(
        new Dictionary<string, WhisparrHeldCard>(StringComparer.Ordinal),
        new HashSet<string>(StringComparer.Ordinal));
}
