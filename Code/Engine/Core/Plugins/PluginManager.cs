// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Project;
using Fluxion.Core.Threading;
using Fluxion.Core.World;

namespace Fluxion.Core.Plugins;

/// <summary>Why a plugin that a project turns on cannot be on.</summary>
/// <param name="Lacking">Its name, where another one has to be turned on for it.</param>
/// <param name="Needed">The id of that other one.</param>
public sealed record UnfitPlugin(string Message, string? Lacking = null, string? Needed = null)
{
    /// <summary>The plugin that is turned on and that this program knows nothing of. A tool that is not the game itself has fewer than the game may have.</summary>
    public string? Unknown { get; init; }
}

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
    /// <summary>How many of <see cref="_services"/> have finished their start: they start in the order they stand there.</summary>
    private int _servicesStarted;
    private readonly Dictionary<Type, GameService> _serviceByType = [];
    private readonly Dictionary<Type, object> _settingsByType = [];
    private GameService[] _updated = [];
    private bool _running;
    /// <summary>Those made before the others were started, to prepare themselves.</summary>
    private readonly Dictionary<PluginDescriptor, GamePlugin> _prepared = [];

    /// <summary>Has the plugins of these ids begin with what they need no window and no graphics device for. One that cannot be on begins with
    /// it too: whether it can is asked as it starts.</summary>
    internal void Prepare(IEnumerable<string> enabled, PreparedParts parts)
    {
        foreach (var id in enabled)
        {
            if (PluginCatalog.Find(id) is not { } descriptor || _prepared.ContainsKey(descriptor)) continue;
            (_prepared[descriptor] = descriptor.Create()).Prepare(parts);
        }
    }

    /// <summary>The plugins that are on, in the order they started.</summary>
    public IReadOnlyList<PluginDescriptor> Enabled => _started;

    public bool IsEnabled(string id) => _started.Exists(plugin => plugin.Id == id);

    /// <summary>Reads the settings and starts the plugins <paramref name="project"/> turns on. With
    /// <paramref name="problemsFound"/>, those that cannot be on are left out and said there; without it, they are thrown.</summary>
    public void Start(ProjectFile project, GameApplication? application, string engineVersion, IReadOnlyList<string>? alsoEnabled = null,
        ICollection<UnfitPlugin>? problemsFound = null)
    {
        if (_running) throw new InvalidOperationException("the plugins are started already");
        var order = Order([.. project.EnabledPlugins, .. alsoEnabled ?? []], engineVersion, problemsFound);
        foreach (var settings in SettingsCatalog.All)
            if (settings.Plugin is null || order.Exists(plugin => plugin.Id == settings.Plugin))
                _settingsByType[settings.Type] = project.SettingsOf(settings);
        _running = true;
        var context = new PluginContext(this, application);
        foreach (var descriptor in order)
        {
            if (!_prepared.Remove(descriptor, out var plugin)) plugin = descriptor.Create();
            _started.Add(descriptor);
            _plugins.Add(plugin);
            _firstService.Add(_services.Count);
            foreach (var service in descriptor.Services)
            {
                var made = service.Create(context);
                _services.Add(made);
                _serviceByType[service.Type] = made;
                WorkInTurns.MayPause();
            }
            plugin.Start(context);
            for (; _servicesStarted < _services.Count; _servicesStarted++) _services[_servicesStarted].RunStart();
            WorkInTurns.MayPause();
        }
        _updated = [.. _services];
        _prepared.Clear();
    }

    /// <summary>The graphics interface that the plugins turned on draw best with, the first's that says so (<see cref="PluginAttribute.Graphics"/>),
    /// or <see cref="Rhi.Backend.Auto"/>: asked before they start, as they start with it.</summary>
    internal static Rhi.Backend GraphicsFor(IEnumerable<string> enabled) =>
        enabled.Select(id => PluginCatalog.Find(id)?.Graphics ?? Rhi.Backend.Auto).FirstOrDefault(graphics => graphics != Rhi.Backend.Auto);

    /// <summary>The plugins in the order they start: each after those it depends on and those it uses that are on,
    /// otherwise as the project lists them.</summary>
    private static List<PluginDescriptor> Order(IReadOnlyList<string> enabled, string engineVersion, ICollection<UnfitPlugin>? problemsFound)
    {
        var problems = new List<UnfitPlugin>();
        var wanted = new List<PluginDescriptor>();
        foreach (var id in enabled)
        {
            if (PluginCatalog.Find(id) is not { } plugin) problems.Add(new($"the plugin {id} is turned on but is not built into the game") { Unknown = id });
            else if (!wanted.Contains(plugin)) wanted.Add(plugin);
        }
        var unfit = new List<PluginDescriptor>();
        foreach (var plugin in wanted)
        {
            var before = problems.Count;
            if (!PluginCatalog.AtLeast(engineVersion, plugin.MinimumEngine))
                problems.Add(new($"{plugin.Name} needs engine {plugin.MinimumEngine}, and this is {engineVersion}"));
            foreach (var needed in plugin.DependsOn)
            {
                var other = wanted.Find(candidate => candidate.Id == needed.Plugin);
                if (other is null) problems.Add(new($"{plugin.Name} needs the plugin {PluginCatalog.Find(needed.Plugin)?.Name ?? needed.Plugin}, which is not on", plugin.Name, needed.Plugin));
                else if (!PluginCatalog.AtLeast(other.Version, needed.MinimumVersion))
                    problems.Add(new($"{plugin.Name} needs {other.Name} {needed.MinimumVersion}, and it is {other.Version}"));
            }
            if (problems.Count > before) unfit.Add(plugin);
        }
        if (problemsFound is not null)
        {
            foreach (var problem in problems) problemsFound.Add(problem);
            // What needs one that is left out goes with it, and says so the next time round.
            if (unfit.Count > 0) return Order([.. wanted.Except(unfit).Select(plugin => plugin.Id)], engineVersion, problemsFound);
        }
        else if (problems.Count > 0) throw new InvalidOperationException(string.Join("; ", problems.Select(problem => problem.Message)));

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

    /// <summary>The same where there may be none: false while no plugin with such a service is on, or it has not started yet. One that uses
    /// another's service where it is there says so with <see cref="UsesIfPresentAttribute"/>, and starts after it.</summary>
    public bool TryGetService<T>(out T service) where T : GameService
    {
        var found = _serviceByType.TryGetValue(typeof(T), out var held);
        service = found ? (T)held! : null!;
        return found;
    }

    /// <summary>Each service's frame, before the game's state.</summary>
    public void Update()
    {
        foreach (var service in _updated) service.RunUpdate();
    }

    /// <summary>Each service writes down what is to be known of it.</summary>
    internal void Describe(string folder)
    {
        foreach (var service in _services) service.RunDescribe(folder);
    }

    /// <summary>The plugins, services and settings sections of the older code made again in the newer, with their
    /// fields kept; each plugin's description is the newer code's, so its systems are the newer ones.</summary>
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Fluxion.Core.Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Fluxion.Core.Scripting.CodeReload.Why)]
    internal void SwapCode(Fluxion.Core.Scripting.CodeReload reload)
    {
        for (var index = 0; index < _started.Count; index++)
            if (PluginCatalog.Find(_started[index].Id) is { } newer) _started[index] = newer;
        for (var index = 0; index < _plugins.Count; index++)
            if (reload.IsPrevious(_plugins[index].GetType()) && reload.Remake(_plugins[index]) is GamePlugin made) _plugins[index] = made;
        for (var index = 0; index < _services.Count; index++)
        {
            var service = _services[index];
            if (!reload.IsPrevious(service.GetType())) continue;
            if (reload.Remake(service) is not GameService made)
            {
                reload.Lose($"Service {service.GetType().Name} does not exist in the new code. The previous version keeps running.");
                continue;
            }
            _services[index] = made;
        }
        Rekey(_serviceByType, reload);
        Rekey(_settingsByType, reload);
        _updated = [.. _services];
    }

    /// <summary>Each value of the older code made again, under the newer code's type.</summary>
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Fluxion.Core.Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Fluxion.Core.Scripting.CodeReload.Why)]
    private static void Rekey<TValue>(Dictionary<Type, TValue> byType, Fluxion.Core.Scripting.CodeReload reload) where TValue : class
    {
        foreach (var (type, value) in byType.ToList())
        {
            if (!reload.IsPrevious(type) && !reload.IsPrevious(value.GetType())) continue;
            byType.Remove(type);
            if (reload.Remake(value) is TValue made) byType[reload.Newer(type) ?? made.GetType()] = made;
            else reload.Lose($"{type.Name} does not exist in the new code and was removed.");
        }
    }

    /// <summary>The systems the plugins that are on list that <paramref name="world"/> does not have: what the newer
    /// code of a reload adds.</summary>
    public void AddMissingSystemsTo(GameWorld world)
    {
        foreach (var plugin in _started)
            foreach (var system in plugin.Systems)
            {
                var made = system();
                if (!world.Schedule.Holds(made.GetType())) world.AddSystem(made);
            }
    }

    /// <summary>The systems of the plugins that are on, added to a world as a state makes it.</summary>
    public void AddSystemsTo(GameWorld world)
    {
        foreach (var plugin in _started)
        {
            foreach (var system in plugin.Systems) world.AddSystem(system());
            WorkInTurns.MayPause();
        }
        foreach (var service in _services)
        {
            service.RunWorldMade(world);
            WorkInTurns.MayPause();
        }
    }

    /// <summary>Each plugin's services stopped and then the plugin, the other way round from how they started. What goes wrong with one is said in
    /// the log, and the rest stop all the same. A service that never got through its start is only let go of.</summary>
    public void Dispose()
    {
        if (!_running) return;
        _running = false;
        _updated = [];
        for (var plugin = _plugins.Count - 1; plugin >= 0; plugin--)
        {
            var name = _started[plugin].Name;
            var end = plugin + 1 < _firstService.Count ? _firstService[plugin + 1] : _services.Count;
            for (var at = end - 1; at >= _firstService[plugin]; at--)
            {
                var service = _services[at];
                if (at < _servicesStarted) Try(name, service, "stopped", service.RunStop);
                Try(name, service, "released", service.Dispose);
            }
            Try(name, _plugins[plugin], "stopped", _plugins[plugin].Stop);
        }
        _servicesStarted = 0;
        _firstService.Clear();
        _services.Clear();
        _serviceByType.Clear();
        _plugins.Clear();
        _started.Clear();
        _settingsByType.Clear();
    }

    /// <summary>Does one step of the end; what goes wrong is said in the log with the plugin's name.</summary>
    private static void Try(string plugin, object part, string step, Action act)
    {
        try
        {
            act();
        }
        catch (Exception stopped) when (Graphics.StoppedCard.IsWhy(stopped))
        {
            // What ends needs the graphics card no more.
            Log.Warning($"Plugin '{plugin}': {part.GetType().Name} was {step} without the graphics card: {stopped.Message}");
        }
        catch (Exception failure)
        {
            Log.Error($"Plugin '{plugin}': {part.GetType().Name} could not be {step}: {failure}");
        }
    }
}
