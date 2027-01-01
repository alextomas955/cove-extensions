using System.Collections.Concurrent;

namespace WhisparrSync.Callback;

/// <summary>
/// The tests of a webhook address that Whisparr runs now, and whether the call of each arrived here.
/// </summary>
/// <remarks>
/// Whisparr reports a passed test for any page that answers. It follows a redirect with a GET, so a login
/// page, or a proxy that sends http to https, passes the test and never brings an import to Cove.
/// </remarks>
internal sealed class RunningWebhookTests
{
    private readonly ConcurrentDictionary<string, bool> _arrived = new(StringComparer.Ordinal);

    /// <summary>Starts a test, and answers the value that its call is known by.</summary>
    public string Start()
    {
        var test = Guid.NewGuid().ToString("N");
        _arrived[test] = false;
        return test;
    }

    /// <summary>Changes nothing where no such test runs, so a caller cannot make this grow.</summary>
    public void NoteArrived(string test) => _arrived.TryUpdate(test, true, false);

    /// <summary>Ends the test, and answers whether its call arrived.</summary>
    public bool End(string test) => _arrived.TryRemove(test, out var arrived) && arrived;
}
