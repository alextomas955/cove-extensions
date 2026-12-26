using System.Net;
using System.Text.Json.Nodes;
using WhisparrSync.Options;
using WhisparrSync.Tests.TestSupport;

namespace WhisparrSync.Tests.Monitoring;

// "Link my files" never moves a file out of the library and never deletes one. Read out of what
// reaches Whisparr, because Whisparr is what would move it.
public sealed class ReflectOwnedNeverTransfersTests
{
    // Whisparr offers exactly two import modes. "copy" links where it can, and "move" takes the file
    // out of the library. No other command and no delete is sent.
    [Fact]
    public async Task ASceneWithTwoFilesIsHandedOverInOneImportThatLinks()
    {
        await using var host = await StartAsync();

        await host.LinkEntityAsync();

        var command = Assert.Single(host.Whisparr.Writes, sent => sent.Route == "command").Json!;
        Assert.Equal(
            ("ManualImport", "copy", 2),
            (command["name"]!.GetValue<string>(), command["importMode"]!.GetValue<string>(),
                command["files"]!.AsArray().Count));
        Assert.DoesNotContain(host.Whisparr.Requests, sent => sent.Method == HttpMethod.Delete);
        Assert.All(
            host.Whisparr.Writes,
            sent => Assert.DoesNotContain("\"importMode\":\"move\"", sent.Body, StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(Library(host) + "/owned/scene.mp4"));
        Assert.True(File.Exists(Library(host) + "/elsewhere/scene.mp4"));
    }

    // A file sent with the unknown quality Whisparr answered would be stored as one below every
    // profile, and Whisparr would then replace it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileWhisparrReadNoQualityForIsNotSentAndTheRunSaysWhy(bool unknown)
    {
        await using var host = await StartAsync();
        host.Whisparr.Answering = sent => sent.Is(HttpMethod.Get, "manualimport")
            ? WhisparrDouble.Json(HttpStatusCode.OK, Unread(sent.Query("folder")!, unknown))
            : null;

        var said = (await host.LinkEntityAsync()).Summaries[^1];

        Assert.DoesNotContain(host.Whisparr.Writes, sent => sent.Route == "command");
        Assert.StartsWith(
            "1 folder created, 2 files linked, 0 imported by Whisparr", said, StringComparison.Ordinal);
        Assert.EndsWith(
            "Some files were not imported: Whisparr gave no quality for them.", said, StringComparison.Ordinal);
    }

    private static async Task<WhisparrSyncHost> StartAsync()
    {
        var host = await ExampleLibrary.StartAsync(held: true);
        await host.StoreOptionsAsync(await host.StoredOptionsAsync() with
        {
            PerformersInWhisparr = PerformersInWhisparr.HiddenByWhisparr,
        });
        await host.AddFileAsync(Library(host) + "/elsewhere/scene.mp4", videoId: 1);
        await host.HoldSetupAsync();
        return host;
    }

    private static string Library(WhisparrSyncHost host) => host.Configuration.CovePaths[0].Path;

    private static string Unread(string path, bool unknown)
    {
        var row = new JsonObject { ["path"] = path };
        if (unknown)
        {
            row["quality"] = new JsonObject { ["quality"] = new JsonObject { ["id"] = 0, ["name"] = "Unknown" } };
            row["languages"] = new JsonArray(new JsonObject { ["id"] = 0, ["name"] = "Unknown" });
        }

        return new JsonArray(row).ToJsonString();
    }
}
