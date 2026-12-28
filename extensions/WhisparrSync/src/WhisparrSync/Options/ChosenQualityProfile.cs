namespace WhisparrSync.Options;

/// <summary>
/// <c>Name</c> is what the profile was called when it was chosen, for a sentence about one Whisparr
/// no longer has.
/// </summary>
/// <remarks>
/// Read it through <see cref="Connection.SettingsProjector.ChosenAt"/>, which compares the address.
/// The connection is saved in another table, so a save that moved it and then failed leaves this
/// behind, and another Whisparr can use the same id for another quality.
/// </remarks>
internal sealed record ChosenQualityProfile
{
    public const int NameMaxLength = 128;

    private readonly string _name = "";

    public string Address { get; init; } = "";

    public int Id { get; init; }

    public string Name
    {
        get => _name;
        init => _name = BoundedText.Shorten(value, NameMaxLength) ?? "";
    }
}
