// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Reflect;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>
/// The scripting core's host with what the engine gives the scripts of every language, and the graph VM registered in it: all that
/// graphs run on. A <see cref="ScriptingHost"/> is one that runs the C# of a game too.
/// <code>
/// using var host = new GraphHost();
/// host.Graphs.Attach(world);
/// world.Spawn().AddGraph(host.Graphs.Load("res://guard.fxgraph", text));
/// </code>
/// </summary>
public sealed class GraphHost : IDisposable
{
    private readonly Registry _types = new();

    public GraphHost()
    {
        _types.AddClrTypes();
        Api = new ScriptApi(_types);
        Engine = new EngineApi(Api);
        Events = new ScriptEvents(Api);
        Host = new ScriptHost(Api, Events);
    }

    /// <summary>The host of the development run a game is in, which reloads its graphs as they are saved; null in a game run on its
    /// own.</summary>
    public static GraphHost? Development { get; set; }

    /// <summary>What the engine gives the scripts of every language.</summary>
    public ScriptApi Api { get; }

    /// <summary>The engine's own part of <see cref="Api"/>, as its assemblies describe it.</summary>
    public EngineApi Engine { get; }

    public ScriptEvents Events { get; }

    /// <summary>The runtimes, their modules, hot reload and diagnostics.</summary>
    public ScriptHost Host { get; }

    /// <summary>The graph VM, and the graphs loaded: there once it is asked for, so that a game without graphs has nothing of it.</summary>
    public Graphs Graphs => _graphs ??= new Graphs(this);

    private Graphs? _graphs;

    public void Dispose()
    {
        if (Development == this) Development = null;
        _graphs?.Dispose();
        Host.Dispose();
        _graphs?.Runtime.Dispose();
        Events.Dispose();
        Engine.Dispose();
        Api.Dispose();
        _types.Dispose();
    }
}
