using Cove.Plugins;

namespace Renamer.Tests.TestSupport;

public sealed class FakeJobProgress : IJobProgress
{
    public List<(double Percent, string? Message)> Reports { get; } = [];

    public double? LastPercent => Reports.Count > 0 ? Reports[^1].Percent : null;

    public void Report(double percent, string? message = null) => Reports.Add((percent, message));
}
