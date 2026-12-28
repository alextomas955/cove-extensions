using System.Text.Json.Serialization;
using Cove.Extensions.Shared;

namespace Renamer.Planner;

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
    // A status added later lands in Attention, so that it is seen and not hidden.
    public static ScanBucketKind Of(RenamerStatus status) => status switch
    {
        RenamerStatus.Rename or RenamerStatus.Move => ScanBucketKind.WillChange,
        RenamerStatus.NoOp => ScanBucketKind.NoChange,
        _ => ScanBucketKind.Attention,
    };
}
