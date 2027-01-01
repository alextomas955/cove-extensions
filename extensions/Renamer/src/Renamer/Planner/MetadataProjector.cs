using System.Globalization;
using Renamer.Engine;
using Renamer.Options;

namespace Renamer.Planner;

// A token with no value is left out and never added as "", so that a {} group around it collapses.
public static class MetadataProjector
{
    public static IReadOnlyDictionary<string, string> Project(
        RenamerEntity entity, RenamerFile file, RenamerOptions options)
    {
        var tokens = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var title = string.IsNullOrEmpty(entity.Title) ? DerivedTitle(entity, options) : entity.Title;
        Put(tokens, Tokens.Title, title);
        Put(tokens, Tokens.StudioCode, entity.Code);
        Put(tokens, Tokens.Studio, entity.StudioName);

        // ParentStudios runs from the nearest parent up.
        if (entity.ParentStudios is { Count: > 0 } parents)
        {
            Put(tokens, Tokens.ParentStudio, parents[0].Name);
        }

        Put(tokens, Tokens.Director, entity.Director);

        if (entity.Date is DateOnly date)
        {
            Put(tokens, Tokens.Date, FormatDate(date, entity.DatePrecision, options.DateFormat));
            Put(tokens, Tokens.Year, date.Year.ToString(CultureInfo.InvariantCulture));
        }

        // Cove stores an unknown width, frame rate or length as 0.
        if (file.Width is int w and > 0)
        {
            Put(tokens, Tokens.Width, w.ToString(CultureInfo.InvariantCulture));
        }

        if (file.Height is int h)
        {
            Put(tokens, Tokens.Height, h.ToString(CultureInfo.InvariantCulture));
        }

        if (file.VideoCodec is { Length: > 0 } vc)
        {
            Put(tokens, Tokens.VideoCodec, vc);
        }

        if (file.AudioCodec is { Length: > 0 } ac)
        {
            Put(tokens, Tokens.AudioCodec, ac);
        }

        // Two decimals, as Cove's own UI shows it.
        if (file.FrameRate is double fr and > 0)
        {
            Put(tokens, Tokens.FrameRate, fr.ToString("0.##", CultureInfo.InvariantCulture));
        }

        if (file.Duration is double dur and > 0)
        {
            Put(tokens, Tokens.Duration, FormatDuration(dur, options.DurationFormat));
        }

        // Cove stores bits per second and the token is in kbps.
        if (file.BitRate is long bps && bps > 0)
        {
            Put(tokens, Tokens.Bitrate, (bps / 1000).ToString(CultureInfo.InvariantCulture));
        }

        Put(tokens, Tokens.Ext, ResolveExt(file));

        return tokens;
    }

    // The title of an item that has none, from its first file's name. The executor saves it with the rename:
    // derived again on the next run, it would come from the renamed file and every decoration in the template
    // would be added twice.
    internal static string? DerivedTitle(RenamerEntity entity, RenamerOptions options)
        => string.IsNullOrEmpty(entity.Title) && options.FilenameAsTitle && entity.Files.Count > 0
            ? PathOps.StemOf(entity.Files[0].Basename)
            : null;

    // The user types the format and .NET refuses some, such as one with an hour in it. One bad setting must not
    // stop a whole plan, so the date then takes the default shape.
    private static string FormatDate(DateOnly date, RenamerDatePrecision precision, string format)
    {
        try
        {
            return KnownPartOf(date, precision, format);
        }
        catch (FormatException)
        {
            return KnownPartOf(date, precision, new RenamerOptions().DateFormat);
        }
    }

    // Cove stores a placeholder for the unknown part of a date. When two dates that differ only in that part, and in
    // their weekday, come out the same, the user's format does not show it and is used as it is.
    private static string KnownPartOf(DateOnly date, RenamerDatePrecision precision, string format)
    {
        var (one, other, known) = precision switch
        {
            RenamerDatePrecision.Day => (date, date, format),
            RenamerDatePrecision.Month =>
                (new DateOnly(date.Year, date.Month, 1), new DateOnly(date.Year, date.Month, 2), "yyyy-MM"),
            RenamerDatePrecision.Year => (new DateOnly(date.Year, 1, 1), new DateOnly(date.Year, 2, 2), "yyyy"),
        };
        bool hidesTheUnknown = Text(one, format) == Text(other, format);
        return Text(date, hidesTheUnknown ? format : known);

        static string Text(DateOnly value, string shape) => value.ToString(shape, CultureInfo.InvariantCulture);
    }

    // The user's format string or an out-of-range duration can make .NET throw, and one bad setting must not
    // stop a whole plan. The token then shows plain seconds.
    private static string FormatDuration(double seconds, string format)
    {
        try
        {
            return TimeSpan.FromSeconds(seconds).ToString(format, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
        {
            return seconds.ToString(CultureInfo.InvariantCulture);
        }
    }

    private static void Put(Dictionary<string, string> tokens, string key, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            tokens[key] = value;
        }
    }

    // The extension on disk and not Cove's Format, which is the container name: an .mkv file has the format
    // "matroska".
    private static string ResolveExt(RenamerFile file)
    {
        var dot = file.Basename.LastIndexOf('.');
        if (dot >= 0 && dot < file.Basename.Length - 1)
        {
            return file.Basename[(dot + 1)..];
        }

        return file.Format ?? string.Empty;
    }
}
