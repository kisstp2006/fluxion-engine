// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>
/// The scripting core's host with the C# runtime and the graph VM registered in it: what runs the game's code in each
/// language, holds it as modules, and says what went wrong in them, with file and line.
/// <code>
/// using var scripting = new ScriptingHost();
/// scripting.CSharp.Attach(world);
/// scripting.Host.Load("Game/Game.csproj", [], out var game);
/// foreach (var said in scripting.Host.Diagnostics(game)) Log.Warning(said.Message);
/// </code>
/// </summary>
public sealed class ScriptingHost : IDisposable
{
    private readonly GraphHost _graphs;
    private readonly bool _isOwn;

    public ScriptingHost() : this(new GraphHost(), isOwn: true) { }

    /// <summary>The C# runtime in the host <paramref name="graphs"/> run on, which stays its maker's to dispose.</summary>
    public ScriptingHost(GraphHost graphs) : this(graphs, isOwn: false) { }

    private ScriptingHost(GraphHost graphs, bool isOwn)
    {
        (_graphs, _isOwn) = (graphs, isOwn);
        CSharp = new CSharpRuntime();
        Host.AddRuntime(CSharp);
    }

    /// <summary>The host <c>fluxion run</c> made for the game it runs, with the project's code as its modules; null in a
    /// game run on its own, whose code is built in.</summary>
    public static ScriptingHost? Development
    {
        get;
        internal set
        {
            field = value;
            GraphHost.Development = value?._graphs;
        }
    }

    /// <inheritdoc cref="GraphHost.Api"/>
    public ScriptApi Api => _graphs.Api;

    /// <inheritdoc cref="GraphHost.Engine"/>
    public EngineApi Engine => _graphs.Engine;

    public ScriptEvents Events => _graphs.Events;

    /// <inheritdoc cref="GraphHost.Host"/>
    public ScriptHost Host => _graphs.Host;

    public CSharpRuntime CSharp { get; }

    /// <inheritdoc cref="GraphHost.Graphs"/>
    public Graphs Graphs => _graphs.Graphs;

    public void Dispose()
    {
        if (Development == this) Development = null;
        if (_isOwn) _graphs.Dispose();
    }
}
