using Cove.Core.Events;
using Cove.Plugins;

namespace Renamer.Tests.TestSupport;

public sealed class CapturingEventBus : IEventBus
{
    public List<CoveEvent> Published { get; } = [];

    public Exception? PublishThrow { get; set; }

    public Action? OnPublish { get; set; }

    public void Publish(CoveEvent evt)
    {
        if (PublishThrow is not null)
        {
            throw PublishThrow;
        }

        Published.Add(evt);
        OnPublish?.Invoke();
    }

    // As Cove's ExtensionEventBridge hands it on.
    public ExtensionEvent DeliveredVideoUpdate(int index)
    {
        var evt = (EntityEvent)Published[index];
        return new ExtensionEvent(
            "video.updated", "video", evt.EntityId,
            evt.Entity is null ? null : new Dictionary<string, object?> { ["entity"] = evt.Entity });
    }

    public IDisposable Subscribe(Action<CoveEvent> handler) => new NoopDisposable();
    public IDisposable Subscribe(EventType type, Action<CoveEvent> handler) => new NoopDisposable();
    public IDisposable Subscribe<T>(Action<T> handler) where T : CoveEvent => new NoopDisposable();

    private sealed class NoopDisposable : IDisposable { public void Dispose() { } }
}
