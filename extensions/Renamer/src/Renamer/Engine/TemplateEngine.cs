using System.Text;
using Renamer.Options;

namespace Renamer.Engine;

public static class Tokens
{
    public const string Title = "title";
    public const string Studio = "studio";
    public const string ParentStudio = "parentStudio";
    public const string StudioCode = "studioCode";
    public const string Director = "director";
    public const string Bitrate = "bitrate";
    public const string Date = "date";
    public const string Year = "year";
    public const string Height = "height";
    public const string Width = "width";
    public const string Resolution = "resolution";
    public const string VideoCodec = "videoCodec";
    public const string AudioCodec = "audioCodec";
    public const string FrameRate = "frameRate";
    public const string Duration = "duration";
    public const string Performers = "performers";
    public const string Tags = "tags";
    public const string Ext = "ext";
}

public static class TemplateEngine
{
    public static RenamerResult Render(
        IReadOnlyDictionary<string, string> tokens,
        IReadOnlyDictionary<string, IReadOnlyList<string>> multiValues,
        RenamerOptions options,
        IReadOnlyList<RenamerPerformer>? performers = null,
        IReadOnlyList<(int Id, string Name)>? tags = null)
        => RenderWithDropped(tokens, multiValues, options, performers, tags).result;

    // dropped holds the DropOrder fields that were left out to make the name fit.
    public static (RenamerResult result, IReadOnlyList<string> dropped) RenderWithDropped(
        IReadOnlyDictionary<string, string> tokens,
        IReadOnlyDictionary<string, IReadOnlyList<string>> multiValues,
        RenamerOptions options,
        IReadOnlyList<RenamerPerformer>? performers = null,
        IReadOnlyList<(int Id, string Name)>? tags = null)
    {
        var resolved = BuildResolvedMap(tokens, multiValues, options, performers, tags);

        // The extension is added after the name, so $ext renders empty inside it.
        string ext = NormalizeExt(Resolve(resolved, Tokens.Ext));

        string filename = RenderFilename(
            options.FilenameTemplate, resolved, options, NoneDropped);

        string folder = RenderFolder(
            options.FolderTemplate, resolved, options, NoneDropped);

        return LengthReducer.Fit(
            folder, filename, ext, options,
            droppedFields =>
            {
                var reduced = new Dictionary<string, string>(resolved, StringComparer.OrdinalIgnoreCase);
                foreach (var f in droppedFields)
                {
                    reduced[f] = string.Empty;
                }

                return (
                    RenderFolder(options.FolderTemplate, reduced, options, droppedFields),
                    RenderFilename(options.FilenameTemplate, reduced, options, droppedFields));
            });
    }

    private static Dictionary<string, string> BuildResolvedMap(
        IReadOnlyDictionary<string, string> tokens,
        IReadOnlyDictionary<string, IReadOnlyList<string>> multiValues,
        RenamerOptions options,
        IReadOnlyList<RenamerPerformer>? performerRecords = null,
        IReadOnlyList<(int Id, string Name)>? tagRefs = null)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in tokens)
        {
            map[kv.Key] = kv.Value;
        }

        ApplyDimensionLabels(map);

        foreach (var key in map.Keys.ToList())
        {
            map[key] = FieldRewriter.RewriteScalar(key, map[key], options);
        }

        if (TryGetMulti(multiValues, Tokens.Performers, out var performers))
        {
            // Before MaxCount is applied, so that a dropped performer frees a place for another one.
            string resolvedTitle = map.TryGetValue(Tokens.Title, out var t) ? t : string.Empty;

            if (performerRecords is not null)
            {
                var survivors = FieldRewriter.DropPerformersInTitle(performerRecords, resolvedTitle, options);
                map[Tokens.Performers] = MultiValue.Resolve(survivors, options.Performers);
            }
            else
            {
                performers = FieldRewriter.DropPerformersInTitle(performers, resolvedTitle, options);
                map[Tokens.Performers] = MultiValue.Resolve(performers, options.Performers);
            }
        }

        if (tagRefs is not null)
        {
            map[Tokens.Tags] = MultiValue.Resolve(tagRefs, options.Tags);
        }
        else if (TryGetMulti(multiValues, Tokens.Tags, out var tags))
        {
            map[Tokens.Tags] = MultiValue.Resolve(tags, options.Tags);
        }

        return map;
    }

    private static void ApplyDimensionLabels(Dictionary<string, string> map)
    {
        // Cove stores an unknown dimension as 0, so that counts as missing. Without both, the token and its
        // group are left out.
        if (!map.ContainsKey(Tokens.Resolution)
            && map.TryGetValue(Tokens.Width, out var w)
            && int.TryParse(w, out var width)
            && width > 0
            && map.TryGetValue(Tokens.Height, out var h)
            && int.TryParse(h, out var height)
            && height > 0)
        {
            map[Tokens.Resolution] = ResolutionLabel.FromDimensions(width, height);
        }

        // After $resolution, which needs the number.
        if (map.TryGetValue(Tokens.Height, out var storedHeight)
            && int.TryParse(storedHeight, out var lines))
        {
            if (lines > 0)
            {
                map[Tokens.Height] = ResolutionLabel.FromHeight(lines);
            }
            else
            {
                map.Remove(Tokens.Height);
            }
        }
    }

    private static bool TryGetMulti(
        IReadOnlyDictionary<string, IReadOnlyList<string>> multiValues,
        string key,
        out IReadOnlyList<string> values)
    {
        foreach (var kv in multiValues)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                values = kv.Value;
                return true;
            }
        }
        values = Array.Empty<string>();
        return false;
    }

    private static string Resolve(IReadOnlyDictionary<string, string> resolved, string name)
        => resolved.TryGetValue(name, out var v) ? v ?? string.Empty : string.Empty;

    private static readonly IReadOnlyCollection<string> NoneDropped = Array.Empty<string>();

    // These tokens replace a resolution tag at the end of the title.
    private static readonly string[] LabelTokens = [Tokens.Resolution, Tokens.Height];

    private static bool WritesLabel(
        List<Segment> segs,
        IReadOnlyDictionary<string, string> resolved,
        IReadOnlyCollection<string> droppedFields)
        => LabelTokens.Any(label =>
            segs.Any(seg =>
                seg.Kind == SegKind.Token
                && string.Equals(seg.Text, label, StringComparison.OrdinalIgnoreCase))
            && (droppedFields.Contains(label, StringComparer.OrdinalIgnoreCase)
                || Resolve(resolved, label).Length > 0));

    // Removes one tag at the end of a title, such as [1080p], [4K] or [368p]. Imported titles can carry any
    // height.
    private static string StripTrailingResolutionTag(string value)
    {
        string trimmed = value.TrimEnd();

        foreach (var label in ResolutionLabel.KnownLabels)
        {
            string tag = "[" + label + "]";
            if (trimmed.EndsWith(tag, StringComparison.OrdinalIgnoreCase))
            {
                return trimmed[..^tag.Length].TrimEnd();
            }
        }

        if (trimmed.EndsWith(']') && TryStripTrailingNumericResTag(trimmed, out var stripped))
        {
            return stripped.TrimEnd();
        }

        return value;
    }

    // Digits and then a 'p'. A number alone, such as [28], can be a serial number and stays.
    private static bool TryStripTrailingNumericResTag(string s, out string stripped)
    {
        stripped = s;
        int close = s.Length - 1;
        if (close < 3)
        {
            return false;
        }

        int i = close - 1;
        if (s[i] is not ('p' or 'P'))
        {
            return false;
        }

        i--;
        int digitsEnd = i;
        while (i >= 0 && char.IsAsciiDigit(s[i]))
        {
            i--;
        }

        if (i == digitsEnd || i < 0 || s[i] != '[')
        {
            return false;
        }

        stripped = s[..i];
        return true;
    }

    // Uses the renderer's own map, so that the required fields are judged by what would be rendered.
    public static string ResolveField(
        IReadOnlyDictionary<string, string> tokens,
        IReadOnlyDictionary<string, IReadOnlyList<string>> multiValues,
        RenamerOptions options,
        string field,
        IReadOnlyList<RenamerPerformer>? performers = null,
        IReadOnlyList<(int Id, string Name)>? tags = null)
    {
        var resolved = BuildResolvedMap(tokens, multiValues, options, performers, tags);
        return Resolve(resolved, field);
    }

    public static bool WouldSanitizeFilename(
        IReadOnlyDictionary<string, string> tokens,
        IReadOnlyDictionary<string, IReadOnlyList<string>> multiValues,
        RenamerOptions options,
        IReadOnlyList<RenamerPerformer>? performers = null,
        IReadOnlyList<(int Id, string Name)>? tags = null)
    {
        var resolved = BuildResolvedMap(tokens, multiValues, options, performers, tags);
        string raw = RenderDeDuped(
            options.FilenameTemplate, resolved, suppressExt: true, NoneDropped);
        raw = ApplyTransforms(raw, options);
        return Sanitizer.CleanSegment(raw, options) != raw;
    }

    // Without this a title that ends in "[1080p]" would show the resolution twice. It also applies when the
    // label was dropped to fit the length, or the title's own tag would take its place.
    private static IReadOnlyDictionary<string, string> WithDeDupedTitle(
        IReadOnlyDictionary<string, string> resolved,
        bool writesLabel)
    {
        if (!writesLabel
            || !resolved.TryGetValue(Tokens.Title, out var title))
        {
            return resolved;
        }

        string stripped = StripTrailingResolutionTag(title);
        if (string.Equals(stripped, title, StringComparison.Ordinal))
        {
            return resolved;
        }

        return new Dictionary<string, string>(resolved, StringComparer.OrdinalIgnoreCase)
        {
            [Tokens.Title] = stripped,
        };
    }

    private static string RenderFilename(
        string template,
        IReadOnlyDictionary<string, string> resolved,
        RenamerOptions options,
        IReadOnlyCollection<string> droppedFields)
    {
        string raw = RenderDeDuped(template, resolved, suppressExt: true, droppedFields);
        raw = ApplyTransforms(raw, options);
        return Sanitizer.CleanSegment(raw, options);
    }

    private static string RenderFolder(
        string template,
        IReadOnlyDictionary<string, string> resolved,
        RenamerOptions options,
        IReadOnlyCollection<string> droppedFields)
    {
        if (string.IsNullOrEmpty(template))
        {
            return string.Empty;
        }

        string raw = RenderDeDuped(template, resolved, suppressExt: false, droppedFields);
        raw = ApplyTransforms(raw, options);

        var cleaned = raw
            .Split('/')
            .Select(seg => Sanitizer.CleanSegment(seg, options))
            .Where(seg => seg.Length > 0);

        var collapsed = FieldRewriter.CollapseConsecutive(cleaned, options);
        return string.Join("/", collapsed);
    }

    private static string RenderDeDuped(
        string template,
        IReadOnlyDictionary<string, string> resolved,
        bool suppressExt,
        IReadOnlyCollection<string> droppedFields)
    {
        var segs = Tokenizer.Scan(template);
        return RenderRaw(
            segs,
            WithDeDupedTitle(resolved, WritesLabel(segs, resolved, droppedFields)),
            suppressExt);
    }

    // A {} group is left out, with its text, when all of its tokens are empty.
    private static string RenderRaw(
        List<Segment> segs,
        IReadOnlyDictionary<string, string> resolved,
        bool suppressExt)
    {
        var sb = new StringBuilder();

        for (int i = 0; i < segs.Count; i++)
        {
            var seg = segs[i];
            switch (seg.Kind)
            {
                case SegKind.Literal:
                    sb.Append(seg.Text);
                    break;

                case SegKind.Token:
                    sb.Append(ResolveToken(seg.Text, resolved, suppressExt));
                    break;

                case SegKind.GroupOpen:
                    i = RenderGroup(segs, i, resolved, suppressExt, sb);
                    break;

                case SegKind.GroupClose:
                    // Never reached: RenderGroup consumes the closing brace.
                    break;
            }
        }

        return sb.ToString();
    }

    // Returns the index of the last segment it used.
    private static int RenderGroup(
        List<Segment> segs,
        int openIdx,
        IReadOnlyDictionary<string, string> resolved,
        bool suppressExt,
        StringBuilder outer)
    {
        var inner = new StringBuilder();
        bool anyTokenNonEmpty = false;
        bool sawToken = false;
        int i = openIdx + 1;

        for (; i < segs.Count; i++)
        {
            var seg = segs[i];
            if (seg.Kind == SegKind.GroupClose)
            {
                break;
            }

            if (seg.Kind == SegKind.Literal)
            {
                inner.Append(seg.Text);
            }
            else if (seg.Kind == SegKind.Token)
            {
                sawToken = true;
                string v = ResolveToken(seg.Text, resolved, suppressExt);
                if (v.Length > 0)
                {
                    anyTokenNonEmpty = true;
                    inner.Append(v);
                }
            }
            else if (seg.Kind == SegKind.GroupOpen)
            {
                i = RenderGroup(segs, i, resolved, suppressExt, inner);
            }
        }

        bool drop = sawToken && !anyTokenNonEmpty;
        if (!drop)
        {
            outer.Append(inner);
        }

        return i;
    }

    private static string ResolveToken(string name, IReadOnlyDictionary<string, string> resolved, bool suppressExt)
    {
        if (suppressExt && string.Equals(name, Tokens.Ext, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        return Resolve(resolved, name);
    }

    private static string ApplyTransforms(string s, RenamerOptions options)
    {
        // First, so that a curly quote made straight here is still removed as an illegal character.
        if (options.NormalizePunctuation)
        {
            s = Sanitizer.NormalizePunctuation(s);
        }

        if (options.AsciiTransliterate)
        {
            s = Sanitizer.Transliterate(s);
        }

        return Sanitizer.ApplyCase(s, options.Case);
    }

    private static string NormalizeExt(string ext)
    {
        if (string.IsNullOrEmpty(ext))
        {
            return string.Empty;
        }

        return ext.StartsWith('.') ? ext : "." + ext;
    }
}
