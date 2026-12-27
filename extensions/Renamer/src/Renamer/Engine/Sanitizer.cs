using System.Globalization;
using System.Text;
using Renamer.Options;

namespace Renamer.Engine;

// Cleans one path segment, so a '/' in it is an illegal character.
public static class Sanitizer
{
    private static readonly char[] Illegal = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };

    private static readonly char[] TrimEdge = { ' ', '.' };

    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public static string CleanSegment(string s, RenamerOptions o)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            AppendCleanChar(sb, ch, o);
        }

        var collapsed = CollapseRuns(sb.ToString(), o);
        var trimmed = TrimEdges(collapsed, o);

        if (IsReservedDeviceName(trimmed))
        {
            // Windows opens the device for CON and also for CON.mkv.
            int dot = trimmed.IndexOf('.');
            return dot < 0 ? trimmed + "_" : trimmed.Insert(dot, "_");
        }

        return trimmed;
    }

    private static void AppendCleanChar(StringBuilder sb, char ch, RenamerOptions o)
    {
        // Before the check for illegal characters, so that a character in both sets is removed and not replaced.
        if (o.RemoveCharacters.Length > 0 && o.RemoveCharacters.Contains(ch))
        {
            return;
        }

        if (char.IsControl(ch))
        {
            return;
        }

        if (Array.IndexOf(Illegal, ch) >= 0)
        {
            if (o.IllegalReplacement is { Length: > 0 } r)
            {
                sb.Append(r);
            }

            return;
        }

        if (ch == ' ' && o.SpaceReplacement is { Length: > 0 } sr)
        {
            sb.Append(sr);
            return;
        }

        sb.Append(ch);
    }

    private static bool IsReservedDeviceName(string segment)
    {
        int dot = segment.IndexOf('.');
        var stem = dot < 0 ? segment : segment.Substring(0, dot);
        return stem.Length > 0 && ReservedDeviceNames.Contains(stem);
    }

    private static string CollapseRuns(string s, RenamerOptions o)
    {
        var spaceRepl = o.SpaceReplacement;
        if (spaceRepl is { Length: > 0 })
        {
            string doubled = spaceRepl + spaceRepl;
            while (s.Contains(doubled))
            {
                s = s.Replace(doubled, spaceRepl);
            }
        }

        if (s.Contains("  "))
        {
            var sb = new StringBuilder(s.Length);
            bool prevSpace = false;
            foreach (var ch in s)
            {
                if (ch == ' ')
                {
                    if (prevSpace)
                    {
                        continue;
                    }

                    prevSpace = true;
                }
                else
                {
                    prevSpace = false;
                }
                sb.Append(ch);
            }
            s = sb.ToString();
        }

        return s;
    }

    private static string TrimEdges(string s, RenamerOptions o)
    {
        var spaceRepl = o.SpaceReplacement;
        if (spaceRepl is { Length: > 0 })
        {
            while (s.StartsWith(spaceRepl, StringComparison.Ordinal))
            {
                s = s.Substring(spaceRepl.Length);
            }

            while (s.EndsWith(spaceRepl, StringComparison.Ordinal))
            {
                s = s.Substring(0, s.Length - spaceRepl.Length);
            }
        }

        return s.Trim(TrimEdge);
    }

    public static string ApplyCase(string s, CaseTransform c) => c switch
    {
        CaseTransform.Lower => s.ToLowerInvariant(),
        CaseTransform.Title => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s.ToLowerInvariant()),
        _ => s,
    };

    // Removes accents only. Text in another script comes back as it was. Do not strip what is not ASCII after
    // this, or such a title becomes empty.
    public static string Transliterate(string s)
    {
        var decomposed = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch);
            }
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    public static string NormalizePunctuation(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            switch (ch)
            {
                case '‘':
                case '’':
                    sb.Append('\'');
                    break;
                case '“':
                case '”':
                    sb.Append('"');
                    break;
                case '–':
                case '—':
                    sb.Append('-');
                    break;
                case '…':
                    sb.Append("...");
                    break;
                default:
                    sb.Append(ch);
                    break;
            }
        }

        return sb.ToString();
    }
}
