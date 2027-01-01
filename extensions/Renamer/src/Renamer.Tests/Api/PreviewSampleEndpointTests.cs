using System.Text;
using System.Text.Json;
using Cove.Extensions.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Renamer.Contracts;
using Renamer.Engine;
using Renamer.Options;
using Renamer.Tests.TestSupport;
using static Renamer.Tests.TestSupport.HttpResultUnwrap;

namespace Renamer.Tests.Api;

public sealed class PreviewSampleEndpointTests
{

    // The handler reads the raw request and parses the body itself.
    private static HttpRequest RequestWithBody(string json)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(json));
        ctx.Request.ContentType = "application/json";
        return ctx.Request;
    }

    private static IReadOnlyList<PreviewSampleResult> Preview(RenamerOptions? options)
    {
        var json = JsonSerializer.Serialize(new PreviewSampleRequest(options), RenamerOptions.JsonOptions);
        return PreviewRaw(json);
    }

    private static IReadOnlyList<PreviewSampleResult> PreviewRaw(string json)
    {
        var ext = RenamerFixture.CreateWithStore();
        var result = ext.PreviewSampleAsync(RequestWithBody(json), default).GetAwaiter().GetResult();
        var ok = Assert.IsType<Ok<IReadOnlyList<PreviewSampleResult>>>(Unwrap(result));
        return ok.Value!;
    }

    private static PreviewSampleResult Sample(IEnumerable<PreviewSampleResult> all, string label)
        => all.Single(r => r.SampleLabel == label);

    // The document describes the camelCase spelling, and the stored options use the member names. The
    // handler accepts both.
    private const string PascalCaseEnvelope = """{ "Options": { "FilenameTemplate": "$title", "Case": "Lower" } }""";
    private const string CamelCaseEnvelope = """{ "options": { "filenameTemplate": "$title", "case": "lower" } }""";

    [Theory]
    [InlineData(PascalCaseEnvelope)]
    [InlineData(CamelCaseEnvelope)]
    public void PreviewSample_AcceptsEitherCasingOfTheDeclaredBody(string body)
    {
        // Written out. An expectation from the engine would agree with it even if the posted case never arrived.
        var video = Sample(PreviewRaw(body), "Video");

        Assert.Equal("the example.mp4", video.NewName);
    }

    [Fact]
    public void PreviewSample_OptionsWithANullListAndAZeroCap_RenderAsASavedLoadWouldRepairThem()
    {
        var repaired = PreviewRaw("""{ "Options": { "DropOrder": null, "FullPathMax": 0 } }""");
        var defaults = PreviewRaw("""{ "Options": {} }""");

        Assert.Equal(defaults.Select(r => r.NewName), repaired.Select(r => r.NewName));
    }

    [Fact]
    public void PreviewSample_DefaultOptions_ReturnsOneSampleOfEachKindOverItsOriginalName()
    {
        var all = Preview(new RenamerOptions());

        Assert.Equal(RenamableKinds.All.Select(kind => kind.ToString()), all.Select(s => s.SampleLabel));
        Assert.Equal("the.example.2021.WEBRip.mp4", Sample(all, "Video").OldName);
    }

    [Theory]
    // The default template is "{$date - }$title{ [$resolution]}".
    [InlineData("Video", "2021-03-14 - The Example [4K].mp4")]
    // No height, so the resolution group collapses with its space and brackets.
    [InlineData("Audio", "2020-01-09 - Track One.flac")]
    // 6000 x 4000 takes its label from the short edge, which outranks the 6K of the long one.
    [InlineData("Image", "2022-07-01 - Sunset [7K].jpg")]
    [InlineData("Text", "2023-11-05 - Field Notes.pdf")]
    public void PreviewSample_DefaultOptions_RendersEachSampleWithNoFlags(string label, string expectedName)
    {
        var sample = Sample(Preview(new RenamerOptions()), label);

        Assert.Equal(expectedName, sample.NewName);
        Assert.Empty(sample.Flags);
        Assert.Empty(sample.DroppedFields);
    }

    public static TheoryData<string, string[]> TokensEachKindNeverHas => new()
    {
        { "Video", [] },
        {
            "Image",
            [Tokens.Director, Tokens.Bitrate, Tokens.VideoCodec, Tokens.AudioCodec, Tokens.FrameRate, Tokens.Duration]
        },
        {
            "Audio",
            [Tokens.Director, Tokens.Height, Tokens.Width, Tokens.Resolution, Tokens.VideoCodec, Tokens.FrameRate]
        },
        {
            "Text",
            [
                Tokens.Director, Tokens.Bitrate, Tokens.Height, Tokens.Width, Tokens.Resolution, Tokens.VideoCodec,
                Tokens.AudioCodec, Tokens.FrameRate, Tokens.Duration,
            ]
        },
    };

    [Theory]
    [MemberData(nameof(TokensEachKindNeverHas))]
    public void PreviewSample_ShowsEveryTokenTheKindCanHave(string label, string[] neverHas)
    {
        // $ext is empty in a filename, because the extension is added after it.
        var tokens = typeof(Tokens).GetFields()
            .Select(field => (string)field.GetRawConstantValue()!)
            .Where(token => token != Tokens.Ext);

        var empty = tokens.Where(token =>
            Sample(Preview(new RenamerOptions { FilenameTemplate = $"x{{${token}}}" }), label)
                .NewName.StartsWith("x.", StringComparison.Ordinal));

        Assert.Equal(neverHas.Order(), empty.Order());
    }

    [Fact]
    public void PreviewSample_DateAndDurationFormats_ShapeTheSamples()
    {
        var video = Sample(
            Preview(new RenamerOptions
            {
                FilenameTemplate = "$date $duration",
                DateFormat = "dd.MM.yyyy",
                DurationFormat = @"mm\-ss",
            }),
            "Video");

        Assert.Equal("14.03.2021 23-45.mp4", video.NewName);
    }

    [Fact]
    public void PreviewSample_GenderSettings_ShapeTheSamples()
    {
        static string Performers(MultiValueOptions performers) => Sample(
            Preview(new RenamerOptions { FilenameTemplate = "$performers", Performers = performers }), "Video").NewName;

        Assert.Equal("Jane Doe.mp4", Performers(new MultiValueOptions { IgnoreGenders = ["Male"] }));
        Assert.Equal("John Roe Jane Doe.mp4", Performers(new MultiValueOptions { GenderOrder = ["Male"] }));
    }

    [Fact]
    public void PreviewSample_AKindsOwnFolder_ReplacesTheDefaultForThatSampleOnly()
    {
        var all = Preview(new RenamerOptions
        {
            FolderTemplate = "$studio",
            Kinds = new() { [RenamerFileKind.Video] = new() { Destination = new() { Template = "$director/$year" } } },
        });

        Assert.Equal("Alex Poe/2021", Sample(all, "Video").Folder);
        Assert.Equal("Acme Studios", Sample(all, "Image").Folder);
    }

    [Fact]
    public void PreviewSample_ADateFormatDotNetRefuses_StillRendersTheSamples()
    {
        var all = Preview(new RenamerOptions { DateFormat = "HH-mm" });

        Assert.Equal("2021-03-14 - The Example [4K].mp4", Sample(all, "Video").NewName);
    }

    [Theory]
    [InlineData("performers", "Jane Doe John Roe")]
    [InlineData("tags", "4k demo")]
    public void PreviewSample_ARuleThatNamesTheUsersOwnItems_LeavesTheSampleNamesIn(string token, string expected)
    {
        // 1 and 2 are also ids of the samples.
        var onlyOwnItems = new MultiValueOptions { WhitelistIds = [4711], BlacklistIds = [1, 2] };

        var video = Sample(
            Preview(new RenamerOptions
            {
                FilenameTemplate = "$" + token,
                Performers = onlyOwnItems,
                Tags = onlyOwnItems,
            }),
            "Video");

        Assert.Equal(expected + ".mp4", video.NewName);
    }

    [Fact]
    public void PreviewSample_StudioTitleResolutionTemplate_RendersVideoName()
    {
        var all = Preview(new RenamerOptions { FilenameTemplate = "$studio - $title [$resolution]" });

        var video = Sample(all, "Video");
        Assert.Equal("Acme Studios - The Example [4K].mp4", video.NewName);
        Assert.Empty(video.Flags);
    }

    [Fact]
    public void PreviewSample_TinyFilenameMax_FlagsLengthReduced_WithNamedDroppedFields()
    {
        var all = Preview(new RenamerOptions
        {
            FilenameTemplate = "$title $videoCodec $audioCodec $resolution",
            FilenameMax = 14, // "The Example" (11) + ".mp4" (4) = 15, one more than fits
        });

        var video = Sample(all, "Video");
        Assert.Contains(PreviewSampleWarning.LengthReduced, video.Flags);
        Assert.NotEmpty(video.DroppedFields);
        // These come first in the default DropOrder.
        Assert.Contains("videoCodec", video.DroppedFields);
        Assert.Contains("audioCodec", video.DroppedFields);
    }

    [Fact]
    public void PreviewSample_RequiredFieldMissing_FlagsGatingSkip()
    {
        var all = Preview(new RenamerOptions { RequiredFields = ["videoCodec"] });

        Assert.Contains(PreviewSampleWarning.GatingSkip, Sample(all, "Image").Flags);
        Assert.Contains(PreviewSampleWarning.GatingSkip, Sample(all, "Audio").Flags);
        Assert.DoesNotContain(PreviewSampleWarning.GatingSkip, Sample(all, "Video").Flags);
    }

    [Fact]
    public void PreviewSample_IllegalCharTemplate_FlagsSanitized()
    {
        var all = Preview(new RenamerOptions { FilenameTemplate = "$title: x" });

        var video = Sample(all, "Video");
        Assert.Contains(PreviewSampleWarning.Sanitized, video.Flags);
        Assert.DoesNotContain(":", video.NewName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("""{ "Options": null }""")]
    [InlineData("{}")]
    public void PreviewSample_NoOptionsInTheBody_RendersTheDefaults(string body)
    {
        Assert.Equal("2021-03-14 - The Example [4K].mp4", Sample(PreviewRaw(body), "Video").NewName);
    }

    [Fact]
    public async Task PreviewSample_MalformedJson_Returns400()
    {
        var ext = RenamerFixture.CreateWithStore();

        var result = await ext.PreviewSampleAsync(RequestWithBody("{ not valid json "), default);

        var bad = Assert.IsType<BadRequestProblem>(Unwrap(result));
        Assert.Equal("INVALID_BODY", bad.Problem.Code);
    }
}
