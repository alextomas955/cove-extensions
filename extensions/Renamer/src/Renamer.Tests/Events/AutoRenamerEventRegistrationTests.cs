using Cove.Plugins;
using Renamer.Tests.TestSupport;

namespace Renamer.Tests.Events;

public sealed class AutoRenamerEventRegistrationTests
{
    private const string OptionsKey = "options";

    private static async Task<FakeStore> DispatchAsync(string eventType, string entityType)
    {
        var extension = RenamerFixture.Create();
        var store = new FakeStore();
        ((IStatefulExtension)extension).SetStore(store);
        await using var journalDb = await JournalOnlyDatabase.CreateAsync();
        await extension.InitializeAsync(journalDb.HostServices().BuildShipped(extension));

        // The load reads the options too.
        store.GetKeys.Clear();

        await ((IEventExtension)extension).OnEventAsync(
            new ExtensionEvent(eventType, entityType, EntityId: 1),
            CancellationToken.None);

        return store;
    }

    [Theory]
    [InlineData("video.updated", "video", true)]
    [InlineData("image.updated", "image", true)]
    // A kind with this hook is renamed on every edit, with no preview. That is on purpose for video and image
    // only.
    [InlineData("audio.updated", "audio", false)]
    [InlineData("gallery.updated", "gallery", false)]
    [InlineData("text.updated", "text", false)]
    public async Task OnlyAHookedKindReachesTheHandler(string eventType, string entityType, bool reaches)
    {
        var store = await DispatchAsync(eventType, entityType);

        if (reaches)
        {
            Assert.Contains(OptionsKey, store.GetKeys);
        }
        else
        {
            Assert.DoesNotContain(OptionsKey, store.GetKeys);
        }
    }

    // A rename on create would work against Cove's scan of the same file.
    [Theory]
    [InlineData("video.created", "video")]
    [InlineData("video.deleted", "video")]
    [InlineData("image.created", "image")]
    [InlineData("image.deleted", "image")]
    public async Task OnlyUpdatesAreHooked(string eventType, string entityType)
    {
        var store = await DispatchAsync(eventType, entityType);

        Assert.DoesNotContain(OptionsKey, store.GetKeys);

        // Shows that the kind is hooked, so only the verb stopped the event above.
        var updated = await DispatchAsync($"{entityType}.updated", entityType);

        Assert.Contains(OptionsKey, updated.GetKeys);
    }
}
