using Cove.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Setup;

namespace WhisparrSync.Tests.TestSupport;

public enum RenamerState
{
    Unresolvable,
    Absent,
    Disabled,
    Active,
}

/// <summary>Cove's own extension manager, holding Renamer in the state a case asks for.</summary>
internal static class RenamerHost
{
    // A Cove without Renamer.
    public static RenamerPresence Presence() => Over(Manager());

    public static async Task<RenamerPresence> PresenceAsync(RenamerState state)
    {
        if (state is RenamerState.Unresolvable)
        {
            return new RenamerPresence(new ServiceCollection().BuildServiceProvider());
        }

        var manager = Manager();
        if (state is not RenamerState.Absent)
        {
            manager.Register(new NamedExtension());
        }

        if (state is RenamerState.Disabled)
        {
            await manager.DisableExtensionAsync(RenamerPresence.RenamerId);
        }

        return Over(manager);
    }

    public static RenamerPresence Over(ExtensionManager manager)
        => new(new ServiceCollection().AddSingleton(manager).BuildServiceProvider());

    public static ExtensionManager Manager()
        => new(new ExtensionContext
        {
            Configuration = new ConfigurationBuilder().Build(),
            DataDirectory = Path.GetTempPath(),
            CoveVersion = "0.0.0",
        });

    public static void Install(ExtensionManager manager) => manager.Register(new NamedExtension());

    private sealed class NamedExtension : IExtension
    {
        public string Id => RenamerPresence.RenamerId;

        public string Name => "Renamer";

        public string Version => "0.0.0";

        public string? Description => null;

        public string? Author => null;

        public string? Url => null;

        public string? IconUrl => null;

        public void ConfigureServices(IServiceCollection services, ExtensionContext context)
        {
        }
    }
}
