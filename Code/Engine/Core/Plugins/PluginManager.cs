// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Application;
using Fluxion.Core.Project;
using Fluxion.Core.World;

namespace Fluxion.Core.Plugins;

/// <summary>The plugins a project turns on, started in the order they need each other, with their services and the
/// settings sections of the engine, the game and the plugins that are on. What is wrong (a plugin not built in, one
/// it needs off or too old, an engine too old, plugins that need each other) is said before anything starts.</summary>
public sealed class PluginManager : IDisposable
{
    private readonly List<PluginDescriptor> _started = [];
    private readonly List<GamePlugin> _plugins = [];
    private readonly List<GameService> _services = [];
    /// <summary>Where each plugin's services start in <see cref="_services"/>.</summary>
    private readonly List<int> _firstService = [];
    private readonly Dictionary<Type, GameService> _serviceByType = [];
    private readonly Dictionary<Type, object> _settingsByType = [];
    private GameService[] _updated = [];
    private bool _running;

    /// <summary>The plugins that are on, in the order they started.</summary>
    public IReadOnlyList<PluginDescriptor> Enabled => _started;

    public bool IsEnabled(string id) => _started.Exists(plugin => plugin.Id == id);

    /// <summary>Reads the settings and starts the plugins <paramref name="project"/> turns on.</summary>
    public void Start(ProjectFile project, GameApplication? application, string engineVersion, IReadOnlyList<string>? alsoEnabled = null)
    {
        if (_running) throw new InvalidOperationException("the plugins are started already");
        var order = Order([.. project.EnabledPlugins, .. alsoEnabled ?? []], engineVersion);
        foreach (var settings in SettingsCatalog.All)
            if (settings.Plugin is null || order.Exists(plugin => plugin.Id == settings.Plugin))
                _settingsByType[settings.Type] = project.ReadSettings(settings);
        _running = true;
        var context = new PluginContext(this, application);
        foreach (var descriptor in order)
        {
            var plugin = descriptor.Create();
            _started.Add(descriptor);
            _plugins.Add(plugin);
            var first = _services.Count;
            _firstService.Add(first);
            foreach (var service in descriptor.Services)
            {
                var made = service.Create(context);
                _services.Add(made);
                _serviceByType[service.Type] = made;
            }
            plugin.Start(context);
            for (var at = first; at < _services.Count; at++) _services[at].RunStart();
        }
        _updated = [.. _services];
    }

    /// <summary>The plugins in the order they start: each after those it depends on and those it uses that are on,
    /// otherwise as the project lists them.</summary>
    private static List<PluginDescriptor> Order(IReadOnlyList<string> enabled, string engineVersion)
    {
        var problems = new List<string>();
        var wanted = new List<PluginDescriptor>();
        foreach (var id in enabled)
        {
            if (PluginCatalog.Find(id) is not { } plugin) problems.Add($"the plugin {id} is turned on but is not built into the game");
            else if (!wanted.Contains(plugin)) wanted.Add(plugin);
        }
        foreach (var plugin in wanted)
        {
            if (!PluginCatalog.AtLeast(engineVersion, plugin.MinimumEngine))
                problems.Add($"{plugin.Name} needs engine {plugin.MinimumEngine}, and this is {engineVersion}");
            foreach (var needed in plugin.DependsOn)
            {
                var other = wanted.Find(candidate => candidate.Id == needed.Plugin);
                if (other is null) problems.Add($"{plugin.Name} needs the plugin {needed.Plugin}, which is not on");
                else if (!PluginCatalog.AtLeast(other.Version, needed.MinimumVersion))
                    problems.Add($"{plugin.Name} needs {other.Name} {needed.MinimumVersion}, and it is {other.Version}");
            }
        }
        if (problems.Count > 0) throw new InvalidOperationException(string.Join("; ", problems));

        var order = new List<PluginDescriptor>(wanted.Count);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        void Visit(PluginDescriptor plugin)
        {
            if (order.Contains(plugin)) return;
            if (!visiting.Add(plugin.Id)) throw new InvalidOperationException($"{plugin.Name} and the plugins it needs need each other");
            foreach (var needed in plugin.DependsOn) Visit(wanted.Find(candidate => candidate.Id == needed.Plugin)!);
            foreach (var used in plugin.UsesIfPresent)
                if (wanted.Find(candidate => candidate.Id == used) is { } present) Visit(present);
            visiting.Remove(plugin.Id);
            order.Add(plugin);
        }
        foreach (var plugin in wanted) Visit(plugin);
        return order;
    }

    /// <summary>A settings section of the engine, the game or a plugin that is on.</summary>
    public T Settings<T>() where T : class =>
        _settingsByType.TryGetValue(typeof(T), out var settings) ? (T)settings
            : throw new InvalidOperationException($"{typeof(T).Name} is no settings section of the engine, the game or a plugin that is on");

    public bool TryGetSettings<T>(out T settings) where T : class
    {
        var found = _settingsByType.TryGetValue(typeof(T), out var held);
        settings = found ? (T)held! : null!;
        return found;
    }

    /// <summary>A service of a plugin that is on.</summary>
    public T Service<T>() where T : GameService =>
        _serviceByType.TryGetValue(typeof(T), out var service) ? (T)service
            : throw new InvalidOperationException($"{typeof(T).Name} is not a service of a plugin that is on, or not started yet");

    /// <summary>Each service's frame, before the game's state.</summary>
    public void Update()
    {
        foreach (var service in _updated) service.RunUpdate();
    }

    /// <summary>The systems of the plugins that are on, added to a world as a state makes it.</summary>
    public void AddSystemsTo(GameWorld world)
    {
        foreach (var plugin in _started)
            foreach (var system in plugin.Systems) world.AddSystem(system());
        foreach (var service in _services) service.RunWorldMade(world);
    }

    /// <summary>Each plugin's services stopped and then the plugin, the other way round from how they started.</summary>
    public void Dispose()
    {
        if (!_running) return;
        _running = false;
        _updated = [];
        for (var plugin = _plugins.Count - 1; plugin >= 0; plugin--)
        {
            var end = plugin + 1 < _firstService.Count ? _firstService[plugin + 1] : _services.Count;
            for (var at = end - 1; at >= _firstService[plugin]; at--)
            {
                _services[at].RunStop();
                _services[at].Dispose();
            }
            _plugins[plugin].Stop();
        }
        _firstService.Clear();
        _services.Clear();
        _serviceByType.Clear();
        _plugins.Clear();
        _started.Clear();
        _settingsByType.Clear();
    }
}
