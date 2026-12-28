using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cove.Extensions.Shared.Tests;

public sealed class CamelCaseStringEnumConverterTests
{
    [JsonConverter(typeof(CamelCaseStringEnumConverter))]
    public enum ToyStatus
    {
        Rename,
        SkipTooLong,
    }

    private sealed record ToyResponse(ToyStatus Status);

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static readonly JsonSerializerOptions OptionsLevelConverter =
        new() { Converters = { new JsonStringEnumConverter() } };

    // Literals, because a round trip succeeds with any spelling.
    [Theory]
    [InlineData(ToyStatus.Rename, "rename")]
    [InlineData(ToyStatus.SkipTooLong, "skipTooLong")]
    public void AnEnumDeclaringTheConverter_IsWrittenInCamelCase(ToyStatus value, string expected)
    {
        Assert.Equal($"\"{expected}\"", JsonSerializer.Serialize(value));
    }

    [Fact]
    public void TheAttributeApplies_WhereverTheEnumIsReached_IncludingAsAMemberOfAResponse()
    {
        Assert.Equal(
            """{"status":"skipTooLong"}""",
            JsonSerializer.Serialize(
                new ToyResponse(ToyStatus.SkipTooLong), Web));
    }

    [Theory]
    [InlineData("\"skipTooLong\"")]
    [InlineData("\"SkipTooLong\"")]
    public void EitherSpelling_ReadsBack(string json)
    {
        Assert.Equal(ToyStatus.SkipTooLong, JsonSerializer.Deserialize<ToyStatus>(json));
    }

    [Theory]
    [InlineData("7")]
    [InlineData("\"7\"")]
    public void ANumber_IsNotRead(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ToyStatus>(json));
    }

    [Fact]
    public void AConverterOnTheOptions_OutranksTheAttribute()
    {
        Assert.Equal(
            "\"SkipTooLong\"", JsonSerializer.Serialize(ToyStatus.SkipTooLong, OptionsLevelConverter));
    }
}
