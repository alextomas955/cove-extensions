namespace WhisparrSync.Tests.TestSupport;

/// <summary>
/// A finished setup over one studio, one performer and one scene with a file, each with Cove id 1.
/// Whisparr's metadata names that scene and one more, which Cove does not hold. It credits the owned
/// scene to a second performer, which Whisparr hides for as long as nobody adds it.
/// </summary>
internal static class ExampleLibrary
{
    public const string Studio = "11111111-1111-4111-8111-111111111111";

    public const string Performer = "22222222-2222-4222-8222-222222222222";

    public const string HiddenPerformer = "22222222-2222-4222-8222-222222222223";

    public const string OwnedScene = "33333333-3333-4333-8333-333333333331";

    public const string OtherScene = "33333333-3333-4333-8333-333333333332";

    /// <param name="held">Whether Whisparr already holds all of it.</param>
    /// <param name="monitored">Whether Whisparr monitors what it holds.</param>
    /// <param name="clock">The clock the extension runs on, or null for the real one.</param>
    public static async Task<WhisparrSyncHost> StartAsync(
        bool held, bool monitored = true, TimeProvider? clock = null)
    {
        var host = await WhisparrSyncHost.StartAsync(clock: clock);
        var folder = await host.FinishSetupAsync();
        var studio = await host.Library.StudioAsync(Studio);
        var performer = await host.Library.PerformerAsync(Performer);
        var scene = await host.Library.SceneAsync(OwnedScene, studio, performer);
        await host.AddFileAsync(folder + "/owned/scene.mp4", scene);

        var owned = host.Whisparr.Knows(OwnedScene, Studio, [Performer, HiddenPerformer], "Owned Scene");
        var other = host.Whisparr.Knows(OtherScene, Studio, [Performer], "Other Scene");
        if (held)
        {
            host.Whisparr.HoldsStudio(Studio, monitored);
            host.Whisparr.HoldsPerformer(Performer, monitored);
            host.Whisparr.Holds(owned, monitored);
            host.Whisparr.Holds(other, monitored);
        }

        return host;
    }

    /// <summary>Whisparr says that it finished a download of <see cref="OtherScene"/>.</summary>
    public static async Task DeliverOtherSceneAsync(WhisparrSyncHost host)
    {
        Directory.CreateDirectory(host.LibraryFolder + "/arrived");
        await File.WriteAllTextAsync(
            host.LibraryFolder + "/arrived/scene.mp4",
            "an invented download",
            TestContext.Current.CancellationToken);
        using var answered = await host.DeliverAsync(new
        {
            eventType = "Download",
            movie = new { stashId = OtherScene, itemType = "Scene" },
            movieFile = new { path = WhisparrDouble.RootFolder + "/arrived/scene.mp4", size = 20 },
        });
        answered.EnsureSuccessStatusCode();
    }
}
