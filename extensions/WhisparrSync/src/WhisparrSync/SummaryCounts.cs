using System.Globalization;

namespace WhisparrSync;

// The count part of a job summary line. The first figure always stands, so the line says what the
// run did even when that is nothing. A later zero is left out: a standing "0 failed" reads as a
// fault.
internal static class SummaryCounts
{
    // Whisparr can have answered: an answer past the read limit is counted here too.
    internal const string NoAnswer = "with no readable answer from Whisparr";

    internal static string Figures(params ReadOnlySpan<(int Count, string Words)> figures)
    {
        var stated = new List<string>(figures.Length);
        for (var i = 0; i < figures.Length; i++)
        {
            if (i == 0 || figures[i].Count != 0)
            {
                stated.Add(string.Create(
                    CultureInfo.InvariantCulture, $"{figures[i].Count:N0} {figures[i].Words}"));
            }
        }

        return string.Join(", ", stated);
    }

    internal static string Scenes(int count) => count == 1 ? "scene" : "scenes";
}
