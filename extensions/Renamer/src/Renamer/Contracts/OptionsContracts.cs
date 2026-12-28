using Renamer.Options;

namespace Renamer.Contracts;

/// <summary>The saved settings, and whether they can be saved over.</summary>
/// <remarks>
/// <c>Options</c> holds the defaults both when nothing is saved and when the stored settings could not be
/// read; <c>Unreadable</c> marks the second case. A pending flag means that rules in an old format are still
/// waiting for their conversion. They read as empty here, so a save is refused until it has run.
/// </remarks>
public sealed record OptionsView(
    RenamerOptions Options,
    bool PendingNameMigration,
    bool PendingDestinationMigration,
    bool Unreadable);
