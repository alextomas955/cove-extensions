using System.Globalization;
using System.Text.RegularExpressions;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Releases;

internal sealed record ReleaseJudgement(
    ReleaseMatch Match, IReadOnlyList<ReleaseFact> Facts, string? OtherDate, bool MatchedToAnotherScene)
{
    internal static ReleaseJudgement Other { get; } = new(ReleaseMatch.Other, [], null, false);
}

/// <summary>Says how sure it is that a release is one scene, from the name of the release alone.</summary>
/// <remarks>
/// A release is likely when its name holds most of the scene's title and the studio or a performer, or when
/// other facts together name the scene. One fact alone is never enough: studios use a title again, and a
/// performer is in many scenes. The user reads the result and decides, so nothing is downloaded from it.
/// </remarks>
internal sealed partial class ReleaseFit
{
    // Two telling words, or one and a common one.
    private const int LeastTitleWeight = 6;
    private const int LeastTitleWords = 2;
    private const double LeastTitleShare = 0.7;

    // A shorter name is found inside other words.
    private const int ShortestStudio = 4;

    // A list of tags is full of the words that titles are made of.
    private const int CommasInATagList = 3;

    private readonly SceneToFind _scene;
    private readonly string _studio;
    private readonly string[] _performers;
    private readonly string[] _titleWords;
    private readonly int _titleWeight;
    private readonly bool _titleNamesAPerformer;
    private readonly HashSet<string> _numbers;
    private readonly ILookup<string, int> _parts;

    internal ReleaseFit(SceneToFind scene)
    {
        _scene = scene;
        var title = scene.Title ?? "";
        var studio = WebEnding().Replace(scene.Studio ?? "", "");
        _studio = ReleaseWords.Joined(studio);

        // One word can be anybody, and a studio named after its performer says the same thing twice.
        _performers =
        [
            .. scene.Performers
                .Select(ReleaseWords.In)
                .Where(name => name.Length > 1 && !_studio.Contains(string.Concat(name), StringComparison.Ordinal))
                .Select(Phrase),
        ];

        // The words of the performers and the studio are facts of their own.
        var saidElsewhere = scene.Performers.SelectMany(ReleaseWords.In).Concat(ReleaseWords.In(studio)).ToHashSet();
        _titleWords = [.. ReleaseWords.In(title).Distinct().Where(word => !saidElsewhere.Contains(word))];
        _titleWeight = _titleWords.Sum(ReleaseWords.WeightOf);
        var titlePhrase = Phrase(ReleaseWords.In(title));
        _titleNamesAPerformer = _performers.Any(name => titlePhrase.Contains(name, StringComparison.Ordinal));
        _numbers = NumbersIn(title);
        _parts = PartsIn(Date().Replace(title, " "));
    }

    internal ReleaseJudgement Judge(ReleaseOnInstance release)
    {
        var words = ReleaseWords.In(release.Title);
        var phrase = Phrase(words);
        var performers = _performers.Count(name => phrase.Contains(name, StringComparison.Ordinal));
        var numbers = NumbersIn(release.Title);
        var (sameDate, otherDate) = DatesIn(release.Title);

        var matchedHere = release.MatchedSceneId == _scene.SceneId;
        List<ReleaseFact> facts = [];
        Add(ReleaseFact.MatchedByWhisparr, matchedHere);
        Add(ReleaseFact.Title, HoldsTheTitle(release.Title));
        Add(ReleaseFact.SceneNumber, numbers.Overlaps(_numbers));
        Add(ReleaseFact.Studio, _studio.Length >= ShortestStudio
            && string.Concat(words).Contains(_studio, StringComparison.Ordinal));
        Add(ReleaseFact.Performer, performers > 0);
        Add(ReleaseFact.Date, sameDate);

        var isTheScene = matchedHere
            || (!NamesAnotherScene(numbers, performers)
                && !NamesAnotherPart(release.Title)
                && NamesTheScene(facts, performers));
        if (!isTheScene)
        {
            return ReleaseJudgement.Other;
        }

        var matchedElsewhere = release.MatchedSceneId is { } matched && matched != _scene.SceneId;
        return new ReleaseJudgement(
            otherDate is null && !matchedElsewhere ? ReleaseMatch.Likely : ReleaseMatch.Possible,
            facts,
            otherDate,
            matchedElsewhere);

        void Add(ReleaseFact fact, bool holds)
        {
            if (holds)
            {
                facts.Add(fact);
            }
        }
    }

    private bool NamesAnotherScene(HashSet<string> numbers, int performers)
        => (numbers.Count > 0 && _numbers.Count > 0 && !numbers.Overlaps(_numbers))
            || (_titleNamesAPerformer && performers == 0);

    // A release often leaves the number of the part out, and that says nothing.
    private bool NamesAnotherPart(string release)
    {
        // A date after the title is no part. But "rain 02 24 03 12" also reads as the date 02 24 03, so the
        // number of this scene counts wherever it stands.
        var parts = PartsIn(Date().Replace(release, " "));
        var all = PartsIn(release);
        return _parts.Any(part => parts.Contains(part.Key) && !all[part.Key].Concat(parts[part.Key]).Intersect(part).Any());
    }

    private static bool NamesTheScene(List<ReleaseFact> facts, int performers)
    {
        var (studio, performer, date) = (
            facts.Contains(ReleaseFact.Studio), performers > 0, facts.Contains(ReleaseFact.Date));
        return (facts.Contains(ReleaseFact.Title) && (studio || performer))
            || (facts.Contains(ReleaseFact.SceneNumber) && studio && (performer || date))
            || (date && performer && (studio || performers > 1));
    }

    private bool HoldsTheTitle(string release)
    {
        var named = ReleaseWords.In(Bracketed().Replace(
            release, group => group.Value.Count(',') >= CommasInATagList ? " " : group.Value)).ToHashSet();
        var held = _titleWords.Where(named.Contains).ToList();
        var weight = held.Sum(ReleaseWords.WeightOf);
        return held.Count >= LeastTitleWords
            && weight >= LeastTitleWeight
            && weight >= _titleWeight * LeastTitleShare;
    }

    // Sites write the day, the month and the year in any order, and release a scene a day apart. So each
    // reading counts, and a date is another one only where no reading is near.
    private (bool Same, string? Other) DatesIn(string release)
    {
        if (_scene.ReleasedOn is not { } released)
        {
            return (false, null);
        }

        string? other = null;
        foreach (Match written in Date().Matches(release))
        {
            var readings = ReadingsOf(written);
            if (Array.Exists(readings, read => read is { } day && Math.Abs(day.DayNumber - released.DayNumber) <= 1))
            {
                return (true, null);
            }

            if (Array.Exists(readings, read => read is not null))
            {
                other ??= written.Value;
            }
        }

        return (false, other);
    }

    private static DateOnly?[] ReadingsOf(Match written)
    {
        var (first, second, third) = (Part(1), Part(2), Part(3));
        if (written.Groups[1].Length == 4)
        {
            return [Of(first, second, third)];
        }

        return written.Groups[3].Length == 4
            ? [Of(third, second, first), Of(third, first, second)]
            : [Of(2000 + first, second, third), Of(2000 + third, second, first), Of(2000 + third, first, second)];

        int Part(int group) => int.Parse(written.Groups[group].ValueSpan, CultureInfo.InvariantCulture);

        static DateOnly? Of(int year, int month, int day)
            => month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month)
                ? new DateOnly(year, month, day)
                : null;
    }

    private static string Phrase(string[] words) => $" {string.Join(' ', words)} ";

    private static HashSet<string> NumbersIn(string name)
        => [.. SceneNumber().Matches(name).Select(number => number.Value)];

    // The number of a part, by the word before it.
    private static ILookup<string, int> PartsIn(string name)
        => Part().Matches(Phrase(ReleaseWords.In(name))).ToLookup(
            part => part.Groups[1].Value,
            part => int.Parse(part.Groups[2].ValueSpan, CultureInfo.InvariantCulture));

    [GeneratedRegex(@"\.(com|net|org|xxx|tv)$", RegexOptions.IgnoreCase)]
    private static partial Regex WebEnding();

    [GeneratedRegex(@"\[[^\[\]]*\]|\([^()]*\)")]
    private static partial Regex Bracketed();

    // Such as 20-38. Some studios number their scenes by year, and give many of them one title.
    [GeneratedRegex(@"(?<![0-9])(?<![0-9][./-])[0-9]{2}-[0-9]{1,2}(?![0-9])(?![./-][0-9])")]
    private static partial Regex SceneNumber();

    // Such as "auditions 2", and the s2 and the e5 of s02e05.
    [GeneratedRegex(@"(\p{L}+) ?([0-9]{1,3})(?= |e[0-9])")]
    private static partial Regex Part();

    [GeneratedRegex(@"(?<![0-9]|[0-9][eE])(?<![0-9][.-])((?:19|20)[0-9]{2}|[0-9]{2})[-. ]([0-9]{2})[-. ]((?:19|20)[0-9]{2}|[0-9]{2})(?![0-9])")]
    private static partial Regex Date();
}
