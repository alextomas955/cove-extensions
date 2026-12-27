using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Contracts;

/// <summary>One file of a preview.</summary>
/// <remarks>
/// Paths use forward slashes. <c>NewFullPath</c> is the old path for a skip or a no-op, and <c>Reason</c> is
/// null for a rename or a move. <c>InFlightPathOverflow</c> means the copy to another drive needs a temporary
/// name that is too long, so the move will fail although the new path fits.
/// </remarks>
public sealed record PreviewItemView(
    int FileId,
    string OldFullPath,
    string NewFullPath,
    RenamerStatus Status,
    string NewBasename,
    string? Reason,
    bool Suffixed,
    bool Sanitized,
    bool InFlightPathOverflow)
{
    public static PreviewItemView From(RenamerPlanItem item, bool inFlightPathOverflow) => new(
        item.FileId,
        item.OldFullPath,
        item.NewFullPath,
        item.Status,
        item.NewBasename,
        item.Reason,
        item.Suffixed,
        item.Sanitized,
        inFlightPathOverflow);
}

/// <summary>One item per file, in plan order, and the totals for the whole selection.</summary>
public sealed record PreviewResponse(
    IReadOnlyList<PreviewItemView> Items,
    PreviewSummary Summary);

/// <summary>The unsaved settings to show sample names for. Null uses the defaults.</summary>
public sealed record PreviewSampleRequest(RenamerOptions? Options);

[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum PreviewSampleWarning
{
    Empty,

    /// <summary>Characters a file name cannot hold were removed or replaced.</summary>
    Sanitized,

    LengthReduced,

    /// <summary>A required field is missing, so an item like this one would be skipped.</summary>
    GatingSkip,
}

/// <remarks>
/// <c>NewName</c> includes the extension. <c>Folder</c> is relative, and empty when the file stays in its
/// folder. <c>DroppedFields</c> lists the fields left out to shorten the name.
/// </remarks>
public sealed record PreviewSampleResult(
    string SampleLabel,
    string OldName,
    string NewName,
    string Folder,
    PreviewSampleWarning[] Flags,
    string[] DroppedFields);
