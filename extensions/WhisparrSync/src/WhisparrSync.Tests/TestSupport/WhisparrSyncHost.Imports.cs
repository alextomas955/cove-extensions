using Cove.Core.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Contracts;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

/// <summary>One file the library holds, and the scene it is on.</summary>
internal sealed record LibraryFile(string Path, int? VideoId);

// What an import leaves in Cove, and a callback sent past the client.
internal sealed partial class WhisparrSyncHost
{
    /// <summary>The clock of a host that was started with one a case moves.</summary>
    public MovableClock Clock => (MovableClock)Services.GetRequiredService<TimeProvider>();

    /// <summary>The secret Whisparr was given for its webhook.</summary>
    public string CallbackSecret
        => Whisparr.Notifications.Single()["fields"]!.AsArray()
            .Single(one => one!["name"]!.GetValue<string>() == "headers")!["value"]![0]!["value"]!
            .GetValue<string>();

    /// <summary>Sends a delivery and expects Cove to take it.</summary>
    public async Task DeliverTakenAsync(object delivery)
    {
        using var answered = await DeliverAsync(delivery).WaitAsync(Budget, TestContext.Current.CancellationToken);
        answered.EnsureSuccessStatusCode();
    }

    /// <summary>The one file the library holds at /arrived/scene.mp4.</summary>
    public async Task<LibraryFile> ArrivedAsync()
        => Assert.Single(
            await FilesAsync(), file => file.Path.EndsWith("/arrived/scene.mp4", StringComparison.Ordinal));

    /// <summary>Sends <paramref name="body"/> to the callback route as it is, so a case can see it read.</summary>
    public Task<HttpContext> CallbackAsync(
        Stream body, string? secret, long? declaredLength = null)
        => _app.GetTestServer().SendAsync(
            context =>
            {
                context.Request.Method = HttpMethods.Post;
                context.Request.Path = Route("callback");
                context.Request.ContentType = "application/json";
                context.Request.ContentLength = declaredLength;
                context.Request.Body = body;
                if (secret is not null)
                {
                    context.Request.Headers[WebhookBody.SecretHeaderName] = secret;
                }
            },
            Ct);

    /// <summary>Every file in the library, by path.</summary>
    public async Task<IReadOnlyList<LibraryFile>> FilesAsync()
    {
        await using var db = NewContext();
        return [.. (await db.Set<VideoFile>().AsNoTracking().ToListAsync(Ct))
            .Select(file => new LibraryFile(file.Path, file.VideoId))
            .OrderBy(file => file.Path, StringComparer.Ordinal)];
    }

    /// <summary>One scene with its identifiers.</summary>
    public async Task<Video> VideoAsync(int id)
    {
        await using var db = NewContext();
        return await db.Set<Video>().AsNoTracking().Include(video => video.RemoteIds)
            .SingleAsync(video => video.Id == id, Ct);
    }

    /// <summary>The files not imported that the settings page lists, each with its reason and its line.</summary>
    public async Task<IReadOnlyList<(string Root, string Path, ImportRefusalCause Cause)>> RefusedAsync()
        => [.. (await StoredOptionsAsync()).InstanceSettings.ImportRefusals
            .SelectMany(line => line.NewestPaths.Select(entry => (line.Root, entry.Path, entry.Cause)))];
}
