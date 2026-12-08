using WhisparrSync.Addressing;

namespace WhisparrSync.Tests.TestSupport;

internal sealed class CountingSampleFiles(SampleFile? answer) : ISampleFilePort
{
    public int Reads { get; private set; }

    public Task<SampleFile?> ReadSampleFileAsync(string coveRoot, CancellationToken ct)
    {
        Reads++;
        return Task.FromResult(answer);
    }
}
