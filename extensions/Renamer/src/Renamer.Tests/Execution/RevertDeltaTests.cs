using Renamer.Execution;

namespace Renamer.Tests.Execution;

public sealed class RevertDeltaTests
{
    private const string TwoSidecarsAndACaption =
        "s|/media/in/clip.en.vtt|/media/out/My Film.en.vtt\n"
        + "s|/media/in/clip.srt|/media/out/My Film.srt\n"
        + "c|4218|clip.en.vtt";

    [Fact]
    public void TheStoredForm_ReadsBackAsTheMovesAndTheCaptionItNames()
    {
        Assert.True(RevertDelta.TryParse(TwoSidecarsAndACaption, out var delta));

        Assert.Collection(
            delta.Sidecars,
            s =>
            {
                Assert.Equal("/media/in/clip.en.vtt", s.FromPath);
                Assert.Equal("/media/out/My Film.en.vtt", s.ToPath);
            },
            s =>
            {
                Assert.Equal("/media/in/clip.srt", s.FromPath);
                Assert.Equal("/media/out/My Film.srt", s.ToPath);
            });

        var caption = Assert.Single(delta.Captions);
        Assert.Equal(4218, caption.CaptionId);
        // The original name, which undo writes back.
        Assert.Equal("clip.en.vtt", caption.OriginalFilename);
    }

    [Fact]
    public void TheSameDelta_WritesBackToTheSameStoredForm()
    {
        var delta = new RevertDelta(
            [
                new RevertSidecarDelta("/media/in/clip.en.vtt", "/media/out/My Film.en.vtt"),
                new RevertSidecarDelta("/media/in/clip.srt", "/media/out/My Film.srt"),
            ],
            [new RevertCaptionDelta(4218, "clip.en.vtt")]);

        Assert.Equal(TwoSidecarsAndACaption, delta.Serialize());
    }

    [Fact]
    public void ARenameThatMovedNothing_IsTheEmptyMarkerTheColumnAlreadyDefaultsTo()
    {
        Assert.Equal("", RevertDelta.Empty.Serialize());

        Assert.False(RevertDelta.TryParse("", out var fromEmpty));
        Assert.Empty(fromEmpty.Sidecars);
        Assert.Empty(fromEmpty.Captions);

        Assert.False(RevertDelta.TryParse(null, out var fromNull));
        Assert.Empty(fromNull.Sidecars);
        Assert.Empty(fromNull.Captions);
    }

    [Theory]
    // All three characters are legal in a filename. Unescaped, one would split a path into two fields.
    [InlineData(
        @"s|/media/a\pb/c\\d/e\nf.srt|/media/out/My Film.srt",
        "/media/a|b/c\\d/e\nf.srt",
        "/media/out/My Film.srt")]
    [InlineData(
        "s|/média/Amélie - 2001/clip.srt|/média/Amélie - 2001/Amélie.srt",
        "/média/Amélie - 2001/clip.srt",
        "/média/Amélie - 2001/Amélie.srt")]
    public void APathHoldingTheFormatsOwnSeparatorsOrNonAscii_SurvivesBothDirections(
        string stored, string expectedFrom, string expectedTo)
    {
        Assert.True(RevertDelta.TryParse(stored, out var delta));
        var sidecar = Assert.Single(delta.Sidecars);
        Assert.Equal(expectedFrom, sidecar.FromPath);
        Assert.Equal(expectedTo, sidecar.ToPath);

        Assert.Equal(stored, new RevertDelta([sidecar], []).Serialize());
    }

    [Fact]
    public void AValueFromAnUnknownVariant_YieldsWhatItCanAndDropsTheRest()
    {
        // Unknown shape, too short, an id that is no number, and an extra field. The rest must still be read.
        const string mixed =
            "x|something|this code has never seen\n"
            + "s|/media/in/only-one-field\n"
            + "c|not-a-number|clip.en.vtt\n"
            + "s|/media/in/clip.srt|/media/out/My Film.srt|trailing-field-from-a-later-version\n"
            + "c|77|clip.srt";

        Assert.True(RevertDelta.TryParse(mixed, out var delta));

        var sidecar = Assert.Single(delta.Sidecars);
        Assert.Equal("/media/in/clip.srt", sidecar.FromPath);
        Assert.Equal("/media/out/My Film.srt", sidecar.ToPath);

        var caption = Assert.Single(delta.Captions);
        Assert.Equal(77, caption.CaptionId);
        Assert.Equal("clip.srt", caption.OriginalFilename);
    }

    [Fact]
    public void AValueThisCodeCannotReadAtAll_IsEmptyRatherThanAThrow()
    {
        const string unreadable = "x|nothing\nhere|is|readable-because-the-tag-is-unknown";

        Assert.False(RevertDelta.TryParse(unreadable, out var delta));
        Assert.Empty(delta.Sidecars);
        Assert.Empty(delta.Captions);
    }

    [Fact]
    public void AnUnknownEscapeAndATrailingLoneBackslash_DegradeInsteadOfThrowing()
    {
        // \q is no known escape, so only the backslash is dropped, and so is one at the end.
        Assert.True(RevertDelta.TryParse(@"s|/media/in/cl\qip.srt|/media/out/film.srt\", out var delta));

        var sidecar = Assert.Single(delta.Sidecars);
        Assert.Equal("/media/in/clqip.srt", sidecar.FromPath);
        Assert.Equal("/media/out/film.srt", sidecar.ToPath);
    }
}
