using WhisparrSync.Whisparr;

namespace WhisparrSync.Tests.TestSupport;

// Answers the same seam whatever binding is asked for, and records the binding. A case passes
// Bound where a WhisparrClientSource is taken.
internal sealed class RecordingClientSource(IWhisparrClient instance)
{
    // What each caller asked to be bound to, so a case can read the pair a resolution produced. The
    // seam answers one recorder whatever it is handed, and the address and key it was built with say
    // nothing about the ones that were resolved.
    public List<WhisparrBinding> Bindings { get; } = [];

    public IWhisparrClient Bound(WhisparrBinding binding)
    {
        Bindings.Add(binding);
        return instance;
    }
}
