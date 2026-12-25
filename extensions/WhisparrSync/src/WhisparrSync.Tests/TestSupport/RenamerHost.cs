using Cove.Plugins;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Options;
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
internal sealed class RenamerHost
{
    private readonly ExtensionManager _manager = new(new ExtensionContext
    {
        Configuration = new ConfigurationBuilder().Build(),
        DataDirectory = Path.GetTempPath(),
        CoveVersion = "0.0.0",
    });

    /// <summary>The events Cove handed to Renamer.</summary>
    public List<ExtensionEvent> Events { get; } = [];

    /// <summary>What Renamer does with each event.</summary>
    public Func<Task> Handling { get; set; } = () => Task.CompletedTask;

    public ExtensionManager Manager => _manager;

    public RenamerPresence Presence
        => new(new ServiceCollection().AddSingleton(_manager).BuildServiceProvider());

    public WhisparrRenaming Renaming(WhisparrAccess whisparr, OptionsWriteGate gate)
        => new(whisparr, Presence, gate);

    public static RenamerHost WithoutRenamer() => new();

    public static RenamerHost WithRenamer()
    {
        var host = new RenamerHost();
        host.Install();
        return host;
    }

    public static async Task<RenamerPresence> PresenceAsync(RenamerState state)
    {
        switch (state)
        {
            case RenamerState.Unresolvable:
                return new RenamerPresence(new ServiceCollection().BuildServiceProvider());
            case RenamerState.Absent:
                return WithoutRenamer().Presence;
            default:
                var host = WithRenamer();
                if (state is RenamerState.Disabled)
                {
                    await host.DisableAsync();
                }

                return host.Presence;
        }
    }

    public void Install() => _manager.Register(new NamedExtension(this));

    public Task DisableAsync() => _manager.DisableExtensionAsync(RenamerPresence.RenamerId);

    public Task EnableAsync() => _manager.EnableExtensionAsync(RenamerPresence.RenamerId);

    private sealed class NamedExtension(RenamerHost host) : IEventExtension
    {
        public Task OnEventAsync(ExtensionEvent evt, CancellationToken ct = default)
        {
            host.Events.Add(evt);
            return host.Handling();
        }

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
