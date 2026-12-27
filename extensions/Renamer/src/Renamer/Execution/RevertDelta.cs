using System.Globalization;
using System.Text;

namespace Renamer.Execution;

// Both paths are absolute with forward slashes, in the direction of the rename.
public sealed record RevertSidecarDelta(string FromPath, string ToPath);

public sealed record RevertCaptionDelta(int CaptionId, string OriginalFilename);

// What moved along with one file. An undo replays this and never works it out from the file names, because
// a caption's new name cannot be turned back into its old one.
//
// Stored as one record per line: s|fromPath|toPath for a sidecar and c|captionId|originalFilename for a
// caption. Existing installs hold this format. A path can contain a pipe, a line break or a backslash, so
// those are escaped. A record that cannot be read is dropped and never thrown on, because the media file
// must still come back.
public sealed record RevertDelta(
    IReadOnlyList<RevertSidecarDelta> Sidecars,
    IReadOnlyList<RevertCaptionDelta> Captions)
{
    public static readonly RevertDelta Empty = new([], []);

    private const char RecordSep = '\n';
    private const char FieldSep = '|';
    private const char EscapeChar = '\\';
    private const char SidecarTag = 's';
    private const char CaptionTag = 'c';

    public bool IsEmpty => Sidecars.Count == 0 && Captions.Count == 0;

    public string Serialize()
    {
        if (IsEmpty)
        {
            return "";
        }

        var sb = new StringBuilder();
        foreach (var sidecar in Sidecars)
        {
            AppendSeparator(sb);
            sb.Append(SidecarTag).Append(FieldSep)
                .Append(Encode(sidecar.FromPath)).Append(FieldSep)
                .Append(Encode(sidecar.ToPath));
        }

        foreach (var caption in Captions)
        {
            AppendSeparator(sb);
            sb.Append(CaptionTag).Append(FieldSep)
                .Append(caption.CaptionId.ToString(CultureInfo.InvariantCulture)).Append(FieldSep)
                .Append(Encode(caption.OriginalFilename));
        }

        return sb.ToString();
    }

    // The out value is always usable. False only means there was nothing in it.
    public static bool TryParse(string? serialized, out RevertDelta delta)
    {
        delta = Empty;
        if (string.IsNullOrEmpty(serialized))
        {
            return false;
        }

        var sidecars = new List<RevertSidecarDelta>();
        var captions = new List<RevertCaptionDelta>();

        foreach (var line in serialized.Split(RecordSep))
        {
            if (line.Length == 0)
            {
                continue;
            }

            var parts = line.Split(FieldSep);
            if (parts.Length < 3)
            {
                continue;
            }

            if (IsTag(parts[0], SidecarTag))
            {
                sidecars.Add(new RevertSidecarDelta(Decode(parts[1]), Decode(parts[2])));
            }
            else if (IsTag(parts[0], CaptionTag)
                     && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int captionId))
            {
                captions.Add(new RevertCaptionDelta(captionId, Decode(parts[2])));
            }
        }

        if (sidecars.Count == 0 && captions.Count == 0)
        {
            return false;
        }

        delta = new RevertDelta(sidecars, captions);
        return true;
    }

    private static bool IsTag(string field, char tag) => field.Length == 1 && field[0] == tag;

    private static void AppendSeparator(StringBuilder sb)
    {
        if (sb.Length > 0)
        {
            sb.Append(RecordSep);
        }
    }

    private static string Encode(string value)
    {
        if (value.IndexOfAny([EscapeChar, FieldSep, '\n', '\r']) < 0)
        {
            return value;
        }

        var sb = new StringBuilder(value.Length + 8);
        foreach (char ch in value)
        {
            switch (ch)
            {
                case EscapeChar: sb.Append(@"\\"); break;
                case FieldSep: sb.Append(@"\p"); break;
                case '\n': sb.Append(@"\n"); break;
                case '\r': sb.Append(@"\r"); break;
                default: sb.Append(ch); break;
            }
        }

        return sb.ToString();
    }

    private static string Decode(string value)
    {
        if (value.IndexOf(EscapeChar) < 0)
        {
            return value;
        }

        var sb = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] != EscapeChar)
            {
                sb.Append(value[i]);
                continue;
            }

            if (i + 1 >= value.Length)
            {
                break;
            }

            char next = value[++i];
            sb.Append(next switch
            {
                EscapeChar => EscapeChar,
                'p' => FieldSep,
                'n' => '\n',
                'r' => '\r',
                _ => next,
            });
        }

        return sb.ToString();
    }
}
