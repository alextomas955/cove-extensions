namespace WhisparrSync.Options;

/// <summary>The quality profile the reader chose for what Cove adds, and the Whisparr it is in.</summary>
/// <remarks>
/// Whisparr is asked for the profile by <c>Id</c>. <c>Name</c> is what it was called when it was
/// chosen, for a sentence about a profile Whisparr no longer has.
/// <para>
/// The address is stored with the profile because the connection is saved in another table. A save
/// that moved the connection and then failed leaves this behind. Another Whisparr can have a profile
/// with the same id and another quality, so it is read through
/// <see cref="Connection.SettingsProjector.ChosenAt"/>, which compares the address.
/// </para>
/// </remarks>
internal sealed record ChosenQualityProfile
{
    /// <summary>The longest name this keeps.</summary>
    public const int NameMaxLength = 128;

    private readonly string _name = "";

    /// <summary>The address of the Whisparr that offered the profile.</summary>
    public string Address { get; init; } = "";

    public int Id { get; init; }

    public string Name
    {
        get => _name;
        init => _name = BoundedText.Shorten(value, NameMaxLength) ?? "";
    }
}
