using Renamer.Engine;
using Renamer.Options;
using Renamer.Planner;

namespace Renamer.Tests.Planner;

public sealed class MetadataProjectorTests
{
    private const double ReferenceDurationSeconds = 5025;

    private static RenamerFile DurationFileRow(double seconds) => new(
        FileId: 7, Kind: RenamerFileKind.Video, Basename: "clip.mkv", ParentFolderId: 9,
        ParentFolderPath: "media/videos", Format: "mkv", Duration: seconds);

    private static RenamerFile VideoFileRow() => new(
        FileId: 1, Kind: RenamerFileKind.Video, Basename: "raw.mkv", ParentFolderId: 5,
        ParentFolderPath: "media/videos", Format: "mkv",
        Width: 1920, Height: 1080, Duration: 3600, VideoCodec: "h264", AudioCodec: "aac", FrameRate: 30);

    private static RenamerEntity VideoEntity(RenamerFile file) => new(
        EntityId: 10, Kind: RenamerFileKind.Video, Title: "My Film", Code: "ABC-1",
        StudioName: "Acme", Date: new DateOnly(2024, 3, 2), Organized: true,
        Performers: [new RenamerPerformer(1, "Bob", null), new RenamerPerformer(2, "Ann", null)],
        TagRefs: [(1, "hd"), (2, "fav")], Files: [file]);

    [Fact]
    public void Duration_DefaultFormat_RendersTheAdvertisedHhMmSsShape()
    {
        var file = DurationFileRow(ReferenceDurationSeconds);
        var tokens = MetadataProjector.Project(VideoEntity(file), file, new RenamerOptions());

        // The settings page shows this same example.
        Assert.Equal("01-23-45", tokens[Tokens.Duration]);
    }

    [Theory]
    [InlineData(@"hh\-mm\-ss", "01-23-45")]
    [InlineData(@"hh\.mm\.ss", "01.23.45")]
    [InlineData(@"mm\-ss", "23-45")]
    public void Duration_HonorsConfiguredFormat(string format, string expected)
    {
        var file = DurationFileRow(ReferenceDurationSeconds);
        var options = new RenamerOptions { DurationFormat = format, FilenameTemplate = "$title [$duration]" };
        var tokens = MetadataProjector.Project(VideoEntity(file), file, options);

        Assert.Equal(expected, tokens[Tokens.Duration]);

        Assert.Equal($"My Film [{expected}]", TemplateEngine.Render(tokens, [], [], options).Filename);
    }

    [Theory]
    [InlineData("HH-mm", RenamerDatePrecision.Day, "2024-03-02")]
    [InlineData(@"yyyy\", RenamerDatePrecision.Day, "2024-03-02")]
    [InlineData("HH-mm", RenamerDatePrecision.Year, "2024")]
    public void Date_InvalidFormat_TakesTheDefaultShape_InsteadOfThrowing(
        string format, RenamerDatePrecision precision, string expected)
    {
        var file = VideoFileRow();
        var entity = VideoEntity(file) with { DatePrecision = precision };

        var tokens = MetadataProjector.Project(entity, file, new RenamerOptions { DateFormat = format });

        Assert.Equal(expected, tokens[Tokens.Date]);
    }

    [Fact]
    public void Duration_InvalidFormat_DegradesToRawSeconds_InsteadOfThrowing()
    {
        // The user types this format, and one bad setting must not stop a whole batch. "Q" is not a valid
        // specifier.
        var file = DurationFileRow(ReferenceDurationSeconds);
        var tokens = MetadataProjector.Project(
            VideoEntity(file), file, new RenamerOptions { DurationFormat = "Q" });

        Assert.Equal("5025", tokens[Tokens.Duration]);
    }

    // Cove stores these rates as fractions. The expected text is what Cove shows for the same file.
    [Theory]
    [InlineData(24000.0 / 1001, "23.98")]
    [InlineData(30000.0 / 1001, "29.97")]
    [InlineData(60000.0 / 1001, "59.94")]
    [InlineData(25.0, "25")]
    [InlineData(60.0, "60")]
    public void FrameRate_RendersTwoDecimals_AndLeavesAWholeRateWhole(double stored, string expected)
    {
        var file = VideoFileRow() with { FrameRate = stored };
        var options = new RenamerOptions { FilenameTemplate = "$title [$frameRate]" };
        var tokens = MetadataProjector.Project(VideoEntity(file), file, options);

        Assert.Equal(expected, tokens[Tokens.FrameRate]);

        Assert.Equal($"My Film [{expected}]", TemplateEngine.Render(tokens, [], [], options).Filename);
    }

    [Fact]
    public void Video_Projects_AllScalarTokens()
    {
        var file = VideoFileRow();
        var tokens = MetadataProjector.Project(VideoEntity(file), file, new RenamerOptions());

        Assert.Equal("My Film", tokens[Tokens.Title]);
        Assert.Equal("ABC-1", tokens[Tokens.StudioCode]);
        Assert.Equal("Acme", tokens[Tokens.Studio]);
        Assert.Equal("1080", tokens[Tokens.Height]);
        Assert.Equal("1920", tokens[Tokens.Width]);
        Assert.Equal("h264", tokens[Tokens.VideoCodec]);
        Assert.Equal("aac", tokens[Tokens.AudioCodec]);
        Assert.Equal("2024-03-02", tokens[Tokens.Date]);
        Assert.Equal("2024", tokens[Tokens.Year]);
        Assert.Equal("mkv", tokens[Tokens.Ext]);
    }

    // Absent and not empty, because only then does a {} group collapse.
    [Theory]
    [MemberData(nameof(FilesWithTokensThatHaveNoStoredValue))]
    public void ATokenWithNoStoredValue_IsAbsent_NotEmptyString_WhateverTheFileKind(
        RenamerFile file, string[] expectedPresent, string[] expectedAbsent)
    {
        var entity = new RenamerEntity(
            EntityId: 20, Kind: file.Kind, Title: "Item", Code: null, StudioName: null,
            Date: null, Organized: true, Performers: [], TagRefs: [], Files: [file]);

        var tokens = MetadataProjector.Project(entity, file, new RenamerOptions());

        Assert.All(expectedPresent, token => Assert.True(tokens.ContainsKey(token), $"{token} is absent"));
        Assert.All(expectedAbsent, token => Assert.False(tokens.ContainsKey(token), $"{token} is present"));
    }

    public static TheoryData<RenamerFile, string[], string[]> FilesWithTokensThatHaveNoStoredValue() => new()
    {
        {
            new RenamerFile(
                FileId: 2, Kind: RenamerFileKind.Audio, Basename: "song.mp3", ParentFolderId: 6,
                ParentFolderPath: "media/audio", Format: "mp3",
                Duration: 200, AudioCodec: "mp3"),
            [Tokens.AudioCodec, Tokens.Duration],
            [Tokens.VideoCodec, Tokens.FrameRate, Tokens.Width, Tokens.Height]
        },
        {
            new RenamerFile(
                FileId: 3, Kind: RenamerFileKind.Image, Basename: "pic.jpg", ParentFolderId: 7,
                ParentFolderPath: "media/images", Format: "jpg",
                Width: 800, Height: 600),
            [Tokens.Width, Tokens.Height],
            [Tokens.VideoCodec, Tokens.AudioCodec, Tokens.FrameRate, Tokens.Duration]
        },
        {
            VideoFileRow(),
            [Tokens.VideoCodec, Tokens.AudioCodec, Tokens.FrameRate, Tokens.Width, Tokens.Height],
            [Tokens.Bitrate, Tokens.ParentStudio, Tokens.Director]
        },
    };

    [Fact]
    public void AnUnknownWidthFrameRateOrLength_IsOmitted_BecauseCoveStoresItAsZero()
    {
        var file = VideoFileRow() with { Width = 0, FrameRate = 0, Duration = 0 };

        var tokens = MetadataProjector.Project(VideoEntity(file), file, new RenamerOptions());

        Assert.False(tokens.ContainsKey(Tokens.Width));
        Assert.False(tokens.ContainsKey(Tokens.FrameRate));
        Assert.False(tokens.ContainsKey(Tokens.Duration));
    }

    [Fact]
    public void EmptyScalars_AreOmitted_NotEmptyString()
    {
        var file = new RenamerFile(
            FileId: 4, Kind: RenamerFileKind.Audio, Basename: "x.mp3", ParentFolderId: 8,
            ParentFolderPath: "a", Format: "mp3", Duration: 1, AudioCodec: "mp3");
        var entity = new RenamerEntity(
            EntityId: 40, Kind: RenamerFileKind.Audio, Title: null, Code: "", StudioName: null,
            Date: null, Organized: true, Performers: [], TagRefs: [], Files: [file]);

        var tokens = MetadataProjector.Project(entity, file, new RenamerOptions { FilenameAsTitle = false });

        Assert.False(tokens.ContainsKey(Tokens.Title));
        Assert.False(tokens.ContainsKey(Tokens.StudioCode));
        Assert.False(tokens.ContainsKey(Tokens.Studio));
        Assert.False(tokens.ContainsKey(Tokens.Date));
        Assert.False(tokens.ContainsKey(Tokens.Year));
    }

    [Fact]
    public void Ext_PrefersOnDiskExtension_OverContainerFormatName()
    {
        // Cove's Format is the container name, "matroska" for an .mkv file.
        var file = new RenamerFile(
            FileId: 5, Kind: RenamerFileKind.Video, Basename: "movie.mkv", ParentFolderId: 9,
            ParentFolderPath: "media/videos", Format: "matroska", Height: 1080);
        var entity = new RenamerEntity(
            EntityId: 50, Kind: RenamerFileKind.Video, Title: "Movie", Code: null, StudioName: null,
            Date: null, Organized: true, Performers: [], TagRefs: [], Files: [file]);

        var tokens = MetadataProjector.Project(entity, file, new RenamerOptions());
        Assert.Equal("mkv", tokens[Tokens.Ext]);

        var result = TemplateEngine.Render(
            tokens, [], [], new RenamerOptions { FilenameTemplate = "$title" });
        Assert.Equal(".mkv", result.Ext);
    }

    [Fact]
    public void Ext_FallsBackToFormat_WhenBasenameHasNoExtension()
    {
        var file = new RenamerFile(
            FileId: 6, Kind: RenamerFileKind.Video, Basename: "movie", ParentFolderId: 9,
            ParentFolderPath: "media/videos", Format: "mkv", Height: 1080);
        var entity = new RenamerEntity(
            EntityId: 60, Kind: RenamerFileKind.Video, Title: "Movie", Code: null, StudioName: null,
            Date: null, Organized: true, Performers: [], TagRefs: [], Files: [file]);

        var tokens = MetadataProjector.Project(entity, file, new RenamerOptions());
        Assert.Equal("mkv", tokens[Tokens.Ext]);
    }

    [Fact]
    public void ProjectorOutput_FedThroughRender_ProducesExpectedName_Video()
    {
        var file = VideoFileRow();
        var tokens = MetadataProjector.Project(VideoEntity(file), file, new RenamerOptions());

        var options = new RenamerOptions { FilenameTemplate = "$studio - $title [$resolution]" };
        var result = TemplateEngine.Render(tokens, [], [], options);

        Assert.Equal("Acme - My Film [1080p]", result.Filename);
        Assert.Equal(".mkv", result.Ext);
    }

    [Fact]
    public void Video_Projects_ParentStudio_Director_Bitrate_WhenPresent()
    {
        var file = VideoFileRow() with { BitRate = 8_000_000 };
        var entity = VideoEntity(file) with
        {
            Director = "Jane Roe",
            ParentStudios = [(Id: 7, Name: "Acme Parent"), (Id: 3, Name: "Acme Grandparent")],
        };

        var tokens = MetadataProjector.Project(entity, file, new RenamerOptions());

        Assert.Equal("Acme Parent", tokens[Tokens.ParentStudio]);
        Assert.Equal("Jane Roe", tokens[Tokens.Director]);
        Assert.Equal("8000", tokens[Tokens.Bitrate]); // Cove stores bits per second
    }

    [Theory]
    [InlineData("My Clip.mkv", "My Clip")]
    [InlineData("README", "README")]
    [InlineData(".gitignore", ".gitignore")] // a leading dot and no extension
    public void Title_FallbackOn_UsesBasenameWithoutExtension_WhenTitleEmpty(string basename, string expected)
    {
        var file = VideoFileRow() with { Basename = basename };
        var entity = VideoEntity(file) with { Title = null };

        var tokens = MetadataProjector.Project(entity, file, new RenamerOptions { FilenameAsTitle = true });

        Assert.Equal(expected, tokens[Tokens.Title]);
    }

    [Fact]
    public void ProjectorOutput_FedThroughRender_DegradesCleanly_Audio()
    {
        var file = new RenamerFile(
            FileId: 5, Kind: RenamerFileKind.Audio, Basename: "song.mp3", ParentFolderId: 9,
            ParentFolderPath: "a", Format: "mp3", Duration: 200, AudioCodec: "mp3");
        var entity = new RenamerEntity(
            EntityId: 50, Kind: RenamerFileKind.Audio, Title: "Track", Code: null, StudioName: null,
            Date: null, Organized: true, Performers: [], TagRefs: [], Files: [file]);
        var tokens = MetadataProjector.Project(entity, file, new RenamerOptions());

        var options = new RenamerOptions { FilenameTemplate = "$title {[$resolution]} {$videoCodec}" };
        var result = TemplateEngine.Render(tokens, [], [], options);

        Assert.Equal("Track", result.Filename);
    }

    // Cove stores a date of which only the year is known as the first of January.
    [Theory]
    [InlineData(RenamerDatePrecision.Year, "yyyy-MM-dd", "2019")]
    [InlineData(RenamerDatePrecision.Year, "dd.MM.yyyy", "2019")]
    [InlineData(RenamerDatePrecision.Year, "yyyy MMMM", "2019")]
    [InlineData(RenamerDatePrecision.Year, "yyyy dddd", "2019")]
    [InlineData(RenamerDatePrecision.Year, "'Year' yy", "Year 19")]
    [InlineData(RenamerDatePrecision.Month, "yyyy-MM-dd", "2019-01")]
    [InlineData(RenamerDatePrecision.Month, "MM.yyyy", "01.2019")]
    [InlineData(RenamerDatePrecision.Day, "dd.MM.yyyy", "01.01.2019")]
    public void Date_NeverShowsAPartThatCoveDoesNotKnow(RenamerDatePrecision precision, string format, string expected)
    {
        var file = VideoFileRow();
        var entity = VideoEntity(file) with { Date = new DateOnly(2019, 1, 1), DatePrecision = precision };
        var tokens = MetadataProjector.Project(entity, file, new RenamerOptions { DateFormat = format });

        Assert.Equal(expected, tokens[Tokens.Date]);
        Assert.Equal("2019", tokens[Tokens.Year]);
    }
}
