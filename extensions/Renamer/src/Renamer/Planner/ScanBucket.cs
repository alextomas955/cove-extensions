using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace Renamer.Planner;

// The three groups a planned file falls into. A dry run filters its rows by them, and a rename counts its
// Attention files as skipped.
[JsonConverter(typeof(CamelCaseStringEnumConverter))]
public enum ScanBucketKind
{
    WillChange,

    // The rows a user must look at: skipped, blocked or failed.
    Attention,

    NoChange,
}

public static class ScanBucket
{
    // Anything that is neither an acting status nor a no-op buckets as Attention, including a status
    // added after this method was written: a new skip reason must surface for review, never be hidden or
    // throw, so the default arm catches it deliberately.
    public static ScanBucketKind Of(RenamerStatus status) => status switch
    {
        RenamerStatus.Rename or RenamerStatus.Move => ScanBucketKind.WillChange,
        RenamerStatus.NoOp => ScanBucketKind.NoChange,
        _ => ScanBucketKind.Attention,
    };
}
