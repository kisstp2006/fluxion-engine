// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;

using Fluxion.Core.World;

namespace Fluxion.Core.Plugins;

/// <summary>A plugin: one per folder of the project's plugin project, or one of the engine's own. Everything in its
/// namespace is its own (its components, systems, services and settings), started while it is on and left out
/// while it is off. Its id is its folder, the last part of its namespace, which <c>plugins.enabled</c> names.
/// <code>
/// namespace MyGame.Plugins.GameJolt;
///
/// [Plugin("Game Jolt API", Version = "1.0.0", MinimumEngine = "0.5")]
/// [DependsOn(typeof(HttpToolsPlugin), MinimumVersion = "1.2")]
/// public sealed class GameJoltPlugin : GamePlugin
/// {
///     public override void Start(PluginContext context) { … }
/// }
/// </code></summary>
public abstract class GamePlugin
{
    /// <summary>What it needs takes a while to make, and needs no window, no graphics device and no other plugin: begun here, it is made
    /// on other threads while those open, and its services take it from <see cref="GameApplication.Prepared"/>. It is asked only
    /// in a game that opens a window of its own, so what finds nothing there makes it itself.</summary>
    public virtual void Prepare(PreparedParts parts) { }

    /// <summary>The plugin's services are made, and started after this.</summary>
    public virtual void Start(PluginContext context) { }

    /// <summary>After its services stopped, as the game ends.</summary>
    public virtual void Stop() { }
}

/// <summary>A singleton a plugin opens with the game, the old autoload: made with what its constructor asks for (its
/// plugin's settings, other services, the application), started in order of need, updated every frame before the
/// game's state, and stopped the other way round.
/// <code>
/// public sealed class GameJolt(GameJoltSettings settings, HttpClientService http) : GameService { … }
/// </code></summary>
public abstract class GameService : IDisposable
{
    protected virtual void Start() { }
    protected virtual void Update() { }
    protected virtual void Stop() { }
    /// <summary>A game state's world is made, its plugins' systems in it and its first frame still to come: where a
    /// service puts in the modules its systems read.</summary>
    protected virtual void WorldMade(GameWorld world) { }

    /// <summary>Asked of a game that a tool runs for this alone (<c>--describe</c>), and that plays nothing: writes into <paramref name="folder"/>, into files of
    /// its own, what is to be known of the game as it is built.</summary>
    protected virtual void Describe(string folder) { }

    /// <summary>Its code was reloaded: it was made again in the newer code with its fields kept, and <c>Start</c> does
    /// not run again.</summary>
    protected virtual void Reloaded() { }

    internal void RunStart() => Start();
    internal void RunWorldMade(GameWorld world) => WorldMade(world);
    internal void RunUpdate() => Update();
    internal void RunDescribe(string folder) => Describe(folder);
    internal void RunStop() => Stop();
    internal void RunReloaded() => Reloaded();

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing) { }
}

/// <summary>What a plugin and a service are started with.</summary>
public sealed class PluginContext
{
    private readonly PluginManager _plugins;

    internal PluginContext(PluginManager plugins, GameApplication? application)
    {
        _plugins = plugins;
        Application = application;
    }

    /// <summary>The application the game runs in; null for plugins started without one, as a tool does.</summary>
    public GameApplication? Application { get; }

    /// <summary>A settings section, as the project file has it.</summary>
    public T Settings<T>() where T : class => _plugins.Settings<T>();

    /// <summary>A service of a plugin that is on and started before the one asking.</summary>
    public T Service<T>() where T : GameService => _plugins.Service<T>();

    /// <summary>The same for a plugin this one only uses where it is on (<see cref="UsesIfPresentAttribute"/>): false where it is not.</summary>
    public bool TryGetService<T>(out T service) where T : GameService => _plugins.TryGetService(out service);
}

/// <summary>Names the plugin, its version and the oldest engine it runs on. <see cref="LeaveOut"/> are globs of its
/// files an export does not ship.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class PluginAttribute(string name) : Attribute
{
    public string Name { get; } = name;
    public string Version { get; set; } = "";
    public string MinimumEngine { get; set; } = "";
    public string Description { get; set; } = "";
    public string[] LeaveOut { get; set; } = [];
    /// <summary>The graphics interface it draws best with: what the game is drawn with while the plugin is on, where neither the program nor the
    /// project names one.</summary>
    public Fluxion.Rhi.Backend Graphics { get; set; }
}

/// <summary>A plugin this one cannot run without: it must be on too, at least at <see cref="MinimumVersion"/>, and
/// starts first.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class DependsOnAttribute(Type plugin) : Attribute
{
    public Type Plugin { get; } = plugin;
    public string MinimumVersion { get; set; } = "";
}

/// <summary>A plugin this one uses when it is on: started first then, and not needed.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class UsesIfPresentAttribute(Type plugin) : Attribute
{
    public Type Plugin { get; } = plugin;
}
