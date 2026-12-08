using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using WhisparrSync.Import;
using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// The shipped root reading, over an instance that answers the root-folder route. A case that counts
// what reached the instance keeps the recorder and reads it with Reads.
internal static class InstanceRoots
{
    public static ReportedRootPort Of(params string[] roots) => ReadFrom(Declaring(roots));

    public static RecordingWhisparrClient Declaring(params string[] roots)
        => new RecordingWhisparrClient().Answering(
            nameof(IWhisparrClient.ReadRootFoldersAsync),
            RecordingWhisparrClient.Json(
                200,
                new JsonArray(
                    [.. roots.Select((root, index) => new JsonObject
                    {
                        ["id"] = index + 1,
                        ["path"] = root,
                        ["accessible"] = true,
                    })]).ToJsonString()));

    public static ReportedRootPort ReadFrom(RecordingWhisparrClient instance)
        => new(
            TestWhisparrClient.SourceOf(instance),
            new RecordingCredentialPort().Holding("http://whisparr:6969", TestWhisparrClient.ApiKey),
            new ReportedRootCache(TimeProvider.System),
            NullLogger<ReportedRootPort>.Instance);

    public static int Reads(this RecordingWhisparrClient instance)
        => instance.Verbs.Count(verb => verb == nameof(IWhisparrClient.ReadRootFoldersAsync));
}
