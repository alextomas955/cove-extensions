using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace WhisparrSync.Releases;

/// <summary>How the names of scenes and releases are split into words, and how much each word says.</summary>
internal static partial class ReleaseWords
{
    private const int FillerWeight = 1;
    private const int CommonWeight = 2;
    private const int TellingWeight = 4;

    // They are in so many titles that they tell no two scenes apart. Spanish ones too, because several large
    // studios title in it.
    private static readonly FrozenSet<string> Fillers = SetOf(
        """
        a about after again al all an and are as at back be been before but by can con de del do down dos e el
        en ever for from get gets go had has have he her him his how i if im in into is it its just la las let
        lets like lo los make makes me more my no not o of off on one only or our out over para por que se she
        so some su take takes than that the their them they this to too two un una up us very was we were what
        when where which while who why with y you your
        """);

    private static readonly FrozenSet<string> Common = SetOf(
        """
        18yo 19yo 4k amateur anal asian ass audition auditions babe babes bad bang bathroom bbc bdsm beach
        beautiful beauty bed bedroom behind best better big blonde blondes blow blowjob blowjobs body bondage
        bonus boobs boss boy boyfriend boys break brother brunette brunettes bukkake busty car casting caught
        chapter christmas cock cocks college come compilation couple creampie creampies cum cumshot cumshots
        cute dad daddy daddys date daughter daughters day deep deepthroat dick dicks dirty doctor double dream
        dreams ebony ep episode erotic experience face facial family fantasy feat first foot footjob foursome
        friend friends fuck fucked fucking fucks full fun game gangbang gape girl girlfriend girls gloryhole
        good great guy guys gym hands handjob happy hard hardcore hd home horny hot hotel hottie house huge
        husband inside interracial interview kiss kisses kitchen last late latina latinas lesbian lesbians life
        little live long love lover lovers loves lust massage masturbation milf milfs mom moms morning mother
        mouth natural naughty need needs never new next nice night nurse office oil oiled old oral orgasm
        orgasms orgy outdoor part party passion passionate perfect petite pick play playing plays please
        pleasure pool porn pounded pov pretty pt public pussy ready real redhead redheads ride rides riding
        right rimjob room rough scene scenes school schoolgirl season second secret secrets sensual session sex
        sexual sexy share shared shares sharing shoot show shower sister sisters slut sluts solo son special
        squirt squirting starring step stepbrother stepdad stepdaughter stepmom stepsister stepson strip student
        suck sucking sucks summer super surprise swallow swallowing swallows sweet talk teacher teen teens tells
        thing threesome tight time tits together touch toy toys vacation video vol volume wants watch watches
        watching way wet wife wild woman women xxx year years yoga young
        """);

    // Without accents and case. An apostrophe joins its word, because releases leave it out.
    internal static string Folded(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (var letter in text.Normalize(NormalizationForm.FormD))
        {
            if (letter is not ('\'' or '’')
                && CharUnicodeInfo.GetUnicodeCategory(letter) is not UnicodeCategory.NonSpacingMark)
            {
                folded.Append(char.ToLowerInvariant(letter));
            }
        }

        return folded.ToString();
    }

    internal static string[] In(string text) => [.. Word().Matches(Folded(text)).Select(word => word.Value)];

    // Studios are written with and without spaces, so they are compared without any.
    internal static string Joined(string text) => string.Concat(In(text));

    internal static int WeightOf(string word)
    {
        if (Fillers.Contains(word))
        {
            return FillerWeight;
        }

        return Common.Contains(word) || Numbering().IsMatch(word) ? CommonWeight : TellingWeight;
    }

    private static FrozenSet<string> SetOf(string words)
        => words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToFrozenSet(StringComparer.Ordinal);

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();

    // A plain number, an age, or the number of a season or an episode.
    [GeneratedRegex(@"^(\d+|\d+yo|s\d+|e\d+|s\d+e\d+)$")]
    private static partial Regex Numbering();
}
