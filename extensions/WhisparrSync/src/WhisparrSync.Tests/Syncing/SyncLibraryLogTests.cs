using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using WhisparrSync.Syncing;
using WhisparrSync.Tests.TestSupport;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.Syncing;

public sealed class SyncLibraryLogTests
{
    [Fact]
    public async Task ASceneWhisparrRefusedIsNamedInTheLogOnceWithTheReason()
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var taken = await OwnsAsync(host, 1);
        var refused = await OwnsAsync(host, 2);
        host.Whisparr.Answering = sent => IsAddOf(sent, Id(2))
            ? Refusal("A movie with this ID was not found. Path: " + sent.Json!["path"]!.GetValue<string>())
            : null;

        await host.SyncLibraryAsync();

        var (level, message) = Assert.Single(Warnings(host));
        Assert.Equal(LogLevel.Warning, level);
        Assert.Equal(
            $"[WhisparrSync] the library sync did not add or move scene {Id(2)} (Cove video {refused}), because "
                + "Whisparr refused it: answered 400: A movie with this ID was not found. Path: (left out)",
            message);
        Assert.NotEqual(taken, refused);
    }

    // The line about the request itself gives the cause, and has no scene in it.
    [Theory]
    [InlineData("movie", null, "no answer arrived")]
    [InlineData("exclusions", null, "no answer arrived")]
    [InlineData("exclusions", HttpStatusCode.InternalServerError, "answered 500")]
    [InlineData("exclusions", HttpStatusCode.OK, "the answer could not be used")]
    public async Task ASceneWhisparrDidNotConfirmIsNamedInTheLogOnceWithTheReason(
        string route, HttpStatusCode? status, string reason)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var video = await OwnsAsync(host, 1);
        host.Whisparr.Answering = sent =>
        {
            var decides = route == "movie"
                ? IsAddOf(sent, Id(1))
                : sent.Is(HttpMethod.Get, route) && sent.Query("stashId") == Id(1);
            if (!decides)
            {
                return null;
            }

            return status is { } answered ? WhisparrDouble.Json(answered, "{}") : WhisparrDouble.Lost();
        };

        await host.SyncLibraryAsync();

        Assert.Equal(
            $"[WhisparrSync] Whisparr did not confirm scene {Id(1)} (Cove video {video}) to the library sync: {reason}",
            Assert.Single(Warnings(host), line => line.Message.Contains(Id(1), StringComparison.Ordinal)).Message);
        Assert.Single(Warnings(host), line => line.Message.Contains("gave no usable answer", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public async Task ARunNamesOnlySoManyScenesAndSaysOnceThatItCountsTheRest(int beyond)
    {
        await using var host = await WhisparrSyncHost.StartSetUpAsync();
        var refused = SyncLibraryWalk.MaxScenesNamed + beyond;
        for (var scene = 1; scene <= refused; scene++)
        {
            await host.Library.SceneAsync(Id(scene));
        }

        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Post, "movie") ? Refusal("Refused") : null;

        await host.SyncLibraryAsync();

        var messages = Warnings(host).Select(line => line.Message).ToList();
        Assert.Equal(
            SyncLibraryWalk.MaxScenesNamed,
            messages.Count(message => message.Contains("Whisparr refused it", StringComparison.Ordinal)));
        Assert.Equal(
            beyond == 0 ? 0 : 1,
            messages.Count(message => message.Contains("counts further ones", StringComparison.Ordinal)));
        Assert.Equal(SyncLibraryWalk.MaxScenesNamed + (beyond == 0 ? 0 : 1), messages.Count);
    }

    [Theory]
    [InlineData("constraint failed\r\n\tUNIQUE\u2028\u001b[31m", "constraint failed UNIQUE (left out)")]
    [InlineData("Path 'D:\\It's here\\a b' is already configured", "Path (left out) is already configured")]
    [InlineData("Root folder '/data/media' does not exist", "Root folder (left out) does not exist")]
    [InlineData(
        "Folder '/data/it's here' is not writable by user 'abc'",
        "Folder (left out) is not writable by user 'abc'")]
    [InlineData("Invalid Path: '/data/it's here'", "Invalid Path: (left out)")]
    [InlineData("Could not open \\\\nas\\media\\a b.mp4", "Could not open (left out)")]
    [InlineData("Failed at https://example.org/?key=1 now", "Failed at (left out)")]
    [InlineData(
        "Studio After Date: [Example [One] Studio] has an after date of 2026-12-06.",
        "Studio After Date: (left out) has an after date of 2026-12-06.")]
    [InlineData("'Title' must not be empty and/or unset.", "'Title' must not be empty and/or unset.")]
    [InlineData("  ", null)]
    public void WhatWhisparrSaysIsOneLineWithNoPathAndNoName(string said, string? logged)
    {
        Assert.Equal(logged, RefusalText.In(new JsonObject { ["message"] = said }.ToJsonString()));
        Assert.Equal(
            logged, RefusalText.In(new JsonArray(new JsonObject { ["errorMessage"] = said }).ToJsonString()));
    }

    // The cut can fall inside a path or a name, whose closing mark is then gone.
    [Theory]
    [InlineData("", "")]
    [InlineData("Path '/data/", "Path (left out)")]
    [InlineData("Studio: [", "Studio: (left out)")]
    public void ALongReasonIsCut(string start, string logged)
    {
        var said = RefusalText.In(
            new JsonObject { ["message"] = start + new string('o', 5000) + "'] end" }.ToJsonString())!;

        Assert.Equal(start.Length == 0 ? new string('o', RefusalText.MaxLength) : logged, said);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("<html>Bad gateway</html>")]
    [InlineData("[]")]
    public void AnAnswerWithNoMessageGivesNoReason(string? body) => Assert.Null(RefusalText.In(body));

    private static string Id(int number)
        => number.ToString("x8", CultureInfo.InvariantCulture) + "-0000-4000-8000-000000000000";

    private static async Task<int> OwnsAsync(WhisparrSyncHost host, int number)
    {
        host.Whisparr.Knows(Id(number));
        var video = await host.Library.SceneAsync(Id(number));
        await host.AddFileAsync($"{host.LibraryFolder}/owned/{Id(number)}.mp4", video);
        return video;
    }

    private static bool IsAddOf(SentRequest sent, string foreignId)
        => sent.Is(HttpMethod.Post, "movie") && sent.Json!["foreignId"]!.GetValue<string>() == foreignId;

    private static HttpResponseMessage Refusal(string said)
        => WhisparrDouble.Json(
            HttpStatusCode.BadRequest,
            new JsonArray(new JsonObject { ["propertyName"] = "ForeignId", ["errorMessage"] = said }).ToJsonString());

    private static List<(LogLevel Level, string Message)> Warnings(WhisparrSyncHost host)
        => [.. host.Log.Lines.Where(line => line.Level >= LogLevel.Warning)];
}
