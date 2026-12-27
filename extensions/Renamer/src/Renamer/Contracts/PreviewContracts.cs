using System.Text.Json.Serialization;
using Cove.Extensions.Shared;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Contracts;

/// <summary>The wire projection of a <see cref="RenamerPlanItem"/> the preview response serializes.</summary>
/// <remarks>
/// The property names are the wire contract the UI reads, serialized camelCase, and <see cref="From"/>
/// is the only mapping from the domain item. Paths are forward-slash, <c>NewFullPath</c> repeats the
/// old path for a no-op or skip, and <c>Reason</c> is null for a plain rename or move.
/// <c>InFlightPathOverflow</c> says the item crosses volumes and its in-flight copy would overrun the
/// path budget, so the move cannot complete even though the planned path fits.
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
    /// <summary>Projects a planned item onto its wire shape.</summary>
    /// <remarks>
    /// <paramref name="inFlightPathOverflow"/> is passed in because the answer needs the volume
    /// classification and the configured path budget. The caller computes it from
    /// <c>BatchPreview.InFlightPathOverflows</c>, the comparison the aggregate's count also reads, so
    /// the count and the flags cannot disagree.
    /// </remarks>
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

/// <summary>The <c>/preview</c> response body: the per-item plan and the whole-batch blast radius.</summary>
/// <remarks>
/// <c>Items</c> holds one <see cref="PreviewItemView"/> per physical file of the selection, in plan
/// order. Both halves ride the same camelCase serializer, and
/// <see cref="PreviewSummary.ConfirmLevel"/> takes its camelCase wire spelling from the converter
/// declared on the enum type.
/// </remarks>
public sealed record PreviewResponse(
    IReadOnlyList<PreviewItemView> Items,
    PreviewSummary Summary);

/// <summary>
/// The body for <c>POST /preview-sample</c>: the unsaved <see cref="RenamerOptions"/> from the
/// settings panel.
/// </summary>
/// <remarks>
/// The endpoint renders the built-in samples through the template engine. Null options fall back to
/// the defaults, as <c>OptionsStore</c> does.
/// </remarks>
public sealed record PreviewSampleRequest(RenamerOptions? Options);

/// <summary>What a live-preview sample has to say about the name rendered for it.</summary>
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum PreviewSampleWarning
{
    /// <summary>The template renders no name.</summary>
    Empty,

    /// <summary>Characters the filesystem refuses were stripped or replaced.</summary>
    Sanitized,

    /// <summary>The name was shortened to fit a length limit.</summary>
    LengthReduced,

    /// <summary>A required field is missing, so an item like this one would be skipped.</summary>
    GatingSkip,
}

/// <summary>One built-in sample's live-preview result, rendered by the real engine.</summary>
/// <remarks>
/// <c>NewName</c> includes the extension and <c>Folder</c> is relative, empty meaning no folder move.
/// <c>Flags</c> is in no significant order. <c>DroppedFields</c> lists the
/// <see cref="Options.RenamerOptions.DropOrder"/> fields the engine dropped when <c>Flags</c> holds
/// <see cref="PreviewSampleWarning.LengthReduced"/>, and is empty otherwise.
/// </remarks>
public sealed record PreviewSampleResult(
    string SampleLabel,
    string OldName,
    string NewName,
    string Folder,
    PreviewSampleWarning[] Flags,
    string[] DroppedFields);
