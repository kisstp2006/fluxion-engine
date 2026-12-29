// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Plugins.Scripting;

namespace Fluxion.Plugins.Graphs;

/// <summary>Scripts made of nodes, on entities beside those of C#. <see cref="GraphsService"/> gives what they run on.</summary>
[Plugin("Graphs", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Scripts made of nodes on the things of a scene, run by a small machine of their own: read from the game's files, their waits counted with their world's time.")]
[FormerName("Scripting")]
public sealed class GraphsPlugin : GamePlugin;

/// <summary>What the project says of graphs.</summary>
[ProjectSettings("graphs", Label = "Graphs")]
public sealed class GraphSettings
{
    /// <summary>How many times one call of a graph may go back to an earlier node, as a loop does at each turn, before it is ended with an
    /// error at that node: it tells of a loop without end where the game would stand still for good. 0 is without a limit.</summary>
    [Range(0, 1_000_000_000)] public int StepsACall = Scripting.Graphs.UsualStepsACall;
}

/// <summary>What the graphs of a game run on: under <c>fluxion run</c> the host that holds the project's C# too and reads what changes again,
/// otherwise one of its own. They are read from the application's files and run in each world it makes. It is made as a game starts that has
/// graphs, so that the first of them does not hold a frame up; a game that has none loads nothing for them.</summary>
public sealed class GraphsService : GameService
{
    private readonly GameApplication? _application;
    private readonly int _stepsACall;
    private GraphHost? _own;
    private Scripting.Graphs? _graphs;

    public GraphsService(PluginContext context, GraphSettings settings)
    {
        (_application, _stepsACall) = (context.Application, settings.StepsACall);
        // An editor asks after them before there is one.
        if (Live.IsExpected || _application?.Files.Assets.HasAny(Scripting.Graphs.Extension) is true) _graphs = Begin();
    }

    public Scripting.Graphs Graphs => _graphs ??= Begin();

    public GraphHost Host => Graphs.Owner;

    private Scripting.Graphs Begin()
    {
        var graphs = (GraphHost.Development ?? (_own = new GraphHost())).Graphs;
        graphs.StepsACall = _stepsACall;
        if (_application is null) return graphs;
        graphs.Attach(_application.Files);
        _application.Resources.AddReloader(graphs);
        if (Live.IsExpected) graphs.Watch = new GraphWatch(graphs, _application);
        return graphs;
    }

    protected override void WorldMade(GameWorld world) => GraphWorld.Join(world, () => Graphs);

    protected override void Update() => _graphs?.Watch?.Tell();

    /// <summary>What graphs of this game can call, by which an export compiles them.</summary>
    protected override void Describe(string folder) => File.WriteAllText(Path.Combine(folder, GraphText.ApiFile), Graphs.Api);

    protected override void Dispose(bool disposing)
    {
        if (_graphs?.Watch is { } watch)
        {
            watch.Dispose();
            _graphs.Watch = null;
        }
        _own?.Dispose();
    }
}
