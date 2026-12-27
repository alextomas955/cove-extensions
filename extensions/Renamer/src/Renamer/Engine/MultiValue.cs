using Renamer.Options;

namespace Renamer.Engine;

public static class MultiValue
{
    // For values without ids, such as the preview samples. The whitelist and blacklist need ids, so they do
    // not apply.
    public static string Resolve(IReadOnlyList<string> values, MultiValueOptions m)
    {
        IEnumerable<string> seq = values;

        if (m.Sort == SortOrder.NameAsc)
        {
            seq = seq.OrderBy(v => v, StringComparer.OrdinalIgnoreCase);
        }

        return string.Join(m.Separator, Capped(seq, m));
    }

    public static string Resolve(IReadOnlyList<(int Id, string Name)> tags, MultiValueOptions m)
    {
        var seq = Filtered(tags, t => t.Id, m);

        if (m.Sort == SortOrder.NameAsc)
        {
            seq = seq.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase);
        }

        return string.Join(m.Separator, Capped(seq, m).Select(t => t.Name));
    }

    // The gender steps run before the max count, so they decide which performers survive the limit.
    public static string Resolve(IReadOnlyList<RenamerPerformer> performers, MultiValueOptions m)
    {
        var seq = Filtered(performers, p => p.Id, m);

        // A performer with no gender is kept.
        if (m.IgnoreGenders.Count > 0)
        {
            seq = seq.Where(p => p.Gender is null
                || !m.IgnoreGenders.Contains(p.Gender, StringComparer.OrdinalIgnoreCase));
        }

        seq = m.Sort switch
        {
            SortOrder.NameAsc => seq.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase),
            SortOrder.IdAsc => seq.OrderBy(p => p.Id),
            _ => seq,
        };

        // A stable sort, so performers of one gender keep the order above.
        if (m.GenderOrder.Count > 0)
        {
            seq = seq.OrderBy(p => GenderRank(p.Gender, m.GenderOrder));
        }

        return string.Join(m.Separator, Capped(seq, m).Select(p => p.Name));
    }

    private static IEnumerable<T> Filtered<T>(IEnumerable<T> values, Func<T, int> id, MultiValueOptions m)
    {
        if (m.WhitelistIds.Count > 0)
        {
            values = values.Where(v => m.WhitelistIds.Contains(id(v)));
        }

        return m.BlacklistIds.Count > 0 ? values.Where(v => !m.BlacklistIds.Contains(id(v))) : values;
    }

    private static List<T> Capped<T>(IEnumerable<T> values, MultiValueOptions m)
    {
        var list = values.ToList();
        if (m.MaxCount <= 0 || list.Count <= m.MaxCount)
        {
            return list;
        }

        return m.OnOverflow == OverflowPolicy.KeepFirst ? list.Take(m.MaxCount).ToList() : [];
    }

    private static int GenderRank(string? gender, List<string> order)
    {
        if (gender is null)
        {
            return order.Count;
        }

        int idx = order.FindIndex(g => string.Equals(g, gender, StringComparison.OrdinalIgnoreCase));
        return idx < 0 ? order.Count : idx;
    }
}
