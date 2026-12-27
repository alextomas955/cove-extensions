using System.Text;

namespace Renamer.Engine;

public enum SegKind { Literal, Token, GroupOpen, GroupClose }

public readonly record struct Segment(SegKind Kind, string Text);

// $$ gives one $, and "$$title" gives a $ followed by the title. A $ before anything but a name stays, and
// so does a } without its {. A { that is never closed still opens a group. Scan never throws.
public static class Tokenizer
{
    public static List<Segment> Scan(string template)
    {
        var segs = new List<Segment>();
        var lit = new StringBuilder();
        int depth = 0;

        for (int i = 0; i < template.Length; i++)
        {
            char c = template[i];
            if (c == '$')
            {
                i = ScanDollar(template, i, segs, lit);
            }
            else if (c == '{')
            {
                Flush(segs, lit);
                segs.Add(new Segment(SegKind.GroupOpen, "{"));
                depth++;
            }
            else if (c == '}')
            {
                if (depth == 0)
                {
                    lit.Append('}');
                }
                else
                {
                    Flush(segs, lit);
                    segs.Add(new Segment(SegKind.GroupClose, "}"));
                    depth--;
                }
            }
            else
            {
                lit.Append(c);
            }
        }

        Flush(segs, lit);
        return segs;
    }

    // Returns the index of the last character it used.
    private static int ScanDollar(string template, int i, List<Segment> segs, StringBuilder lit)
    {
        // In "$$title" only the first $ is used here, so that the loop reads "$title" next.
        if (i + 1 < template.Length && template[i + 1] == '$')
        {
            lit.Append('$');
            bool tokenFollows = i + 2 < template.Length
                && (char.IsLetterOrDigit(template[i + 2]) || template[i + 2] == '_');
            if (!tokenFollows)
            {
                i++;
            }

            return i;
        }

        int j = i + 1;
        while (j < template.Length && (char.IsLetterOrDigit(template[j]) || template[j] == '_'))
        {
            j++;
        }

        if (j == i + 1)
        {
            lit.Append('$');
            return i;
        }

        Flush(segs, lit);
        segs.Add(new Segment(SegKind.Token, template.Substring(i + 1, j - i - 1)));
        return j - 1;
    }

    private static void Flush(List<Segment> segs, StringBuilder lit)
    {
        if (lit.Length > 0)
        {
            segs.Add(new Segment(SegKind.Literal, lit.ToString()));
            lit.Clear();
        }
    }
}
