namespace WhisparrSync.Options;

/// <summary>What the reader chose for every add, and the Whisparr it was chosen in.</summary>
/// <remarks>
/// The address is stored with the values because the connection is saved in another table. A save that
/// moved the connection and then failed leaves these values behind. Another Whisparr can have a
/// profile with the same id and another quality, so they are read through
/// <see cref="Connection.SettingsProjector.ChosenAt"/>, which compares the address.
/// </remarks>
public sealed record ChosenAddValues
{
    /// <summary>The longest root folder path this keeps, which is the longest one Linux opens.</summary>
    public const int RootFolderMaxLength = 4096;

    private readonly string? _rootFolder;

    /// <summary>The address of the Whisparr that offered both values.</summary>
    public string Address { get; init; } = "";

    /// <summary>The quality profile every add names, or null where it takes Whisparr's first one.</summary>
    public ChosenQualityProfile? QualityProfile { get; init; }

    /// <summary>
    /// The root folder an add names where no file decides one, or null where it takes Whisparr's
    /// first one.
    /// </summary>
    /// <remarks>As the instance spells it.</remarks>
    public string? RootFolder
    {
        get => _rootFolder;
        init => _rootFolder = BoundedText.Shorten(value, RootFolderMaxLength);
    }
}

/// <summary>The quality profile the reader chose for what Cove adds.</summary>
/// <remarks>
/// Whisparr is asked for the profile by <c>Id</c>. <c>Name</c> is what it was called when it was
/// chosen, for a sentence about a profile Whisparr no longer has.
/// </remarks>
public sealed record ChosenQualityProfile
{
    /// <summary>The longest name this keeps.</summary>
    public const int NameMaxLength = 128;

    private readonly string _name = "";

    public int Id { get; init; }

    public string Name
    {
        get => _name;
        init => _name = BoundedText.Shorten(value, NameMaxLength) ?? "";
    }
}
