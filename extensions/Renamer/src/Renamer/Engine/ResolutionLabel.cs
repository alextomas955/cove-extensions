using System.Globalization;

namespace Renamer.Engine;

// A copy of the table in Cove's ui/src/utils/resolutionBuckets.ts, so that a label in a file name matches
// the badge Cove shows on the item.
public static class ResolutionLabel
{
    // A frame slightly short of a standard resolution still gets its label.
    private const double LabelMargin = 0.95;

    // By the long edge.
    private static readonly (string Label, int Value, int MinDimension, int MaxDimensionExclusive)[] Buckets =
    [
        ("144p", 144, 144, 341),
        ("240p", 240, 341, 533),
        ("360p", 360, 533, 747),
        ("480p", 480, 747, 907),
        ("540p", 540, 907, 1120),
        ("720p", 720, 1120, 1600),
        ("1080p", 1080, 1600, 2240),
        ("1440p", 1440, 2240, 3200),
        ("4K", 2160, 3200, 4480),
        ("5K", 2880, 4480, 5632),
        ("6K", 3384, 5632, 6656),
        ("7K", 4032, 6656, 7424),
        ("8K", 4320, 7424, 9840),
        ("HUGE", 9999, 9840, int.MaxValue),
    ];

    // By the short edge. The top bucket has no upper bound and names no standard resolution.
    private static readonly (string Label, int Value)[] StandardLabels =
        Buckets.Where(b => b.MaxDimensionExclusive != int.MaxValue)
            .Select(b => (b.Label, b.Value))
            .ToArray();

    public static readonly IReadOnlyList<string> KnownLabels =
        Buckets.Select(b => b.Label).ToArray();

    // The larger label wins, so a portrait file gets the same one as a landscape file of that shape.
    public static string FromDimensions(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return string.Empty;
        }

        int bucket = FindBucket(Math.Max(width, height));
        int standard = FindStandardLabel(Math.Min(width, height));

        if (standard < 0)
        {
            return bucket < 0 ? string.Empty : Buckets[bucket].Label;
        }

        if (bucket < 0 || StandardLabels[standard].Value > Buckets[bucket].Value)
        {
            return StandardLabels[standard].Label;
        }

        return Buckets[bucket].Label;
    }

    // The height itself, such as 432p. From 4K up it is the label that the height fully reaches: 2160 gives
    // 4K and 2159 gives 2159p.
    public static string FromHeight(int height)
    {
        if (height <= 0)
        {
            return string.Empty;
        }

        for (int i = StandardLabels.Length - 1; i >= 0 && StandardLabels[i].Value >= FirstKHeight; i--)
        {
            if (height >= StandardLabels[i].Value)
            {
                return StandardLabels[i].Label;
            }
        }

        return height.ToString(CultureInfo.InvariantCulture) + "p";
    }

    private const int FirstKHeight = 2160;

    private static int FindBucket(int longEdge)
    {
        if (longEdge < Buckets[0].MinDimension)
        {
            return -1;
        }

        for (int i = 0; i < Buckets.Length; i++)
        {
            if (longEdge >= Buckets[i].MinDimension && longEdge < Buckets[i].MaxDimensionExclusive)
            {
                return i;
            }
        }

        return Buckets.Length - 1;
    }

    private static int FindStandardLabel(int shortEdge)
    {
        for (int i = StandardLabels.Length - 1; i >= 0; i--)
        {
            if (shortEdge >= StandardLabels[i].Value * LabelMargin)
            {
                return i;
            }
        }

        return -1;
    }
}
