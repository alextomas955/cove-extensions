using Cove.Core.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Linking;
using WhisparrSync.Paths;

namespace WhisparrSync.Tests.Linking;

// A stop between two files of one scene. No request leaves between them, so no job can be stopped there
// on purpose and the step runs on its own, over real files.
public sealed class TreeReconcileStepTests
{
    [Fact]
    public async Task ABuildStoppedBetweenTwoFilesSaysWhatItLinked()
    {
        var library = Directory.CreateTempSubdirectory("whisparrsync-").FullName.Replace('\\', '/');
        try
        {
            await File.WriteAllTextAsync(library + "/scene.mp4", "an invented scene", Ct);
            using var stopping = new CancellationTokenSource();

            var built = await new TreeReconcileStep(
                new LibraryRoots(new CoveConfiguration()),
                new FileRefusalLog(NullLogger<FileRefusalLog>.Instance)).BuildAsync(
                library, "a", FilesUntilTheStop(library + "/scene.mp4", stopping), stopping.Token);

            Assert.Equal(1, built.Linked);
            Assert.Single(Directory.GetFiles(library + "/.wsync/a"));
        }
        finally
        {
            Directory.Delete(library, recursive: true);
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async IAsyncEnumerable<string> FilesUntilTheStop(string file, CancellationTokenSource stopping)
    {
        yield return file;
        await stopping.CancelAsync();
        yield return file;
    }
}
