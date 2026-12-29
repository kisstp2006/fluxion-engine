// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;

namespace Fluxion.Plugins.Scripting;

/// <summary>The graphs that were read from the game's files are read again as those change, as an editor has a game do that plays beside it. A graph with a
/// problem says so at its node, and the older one runs on.</summary>
public sealed partial class Graphs : IReloader
{
    IEnumerable<string> IReloader.Files => _byAsset.Values.Select(PathNow);

    ReloadWork? IReloader.Reload(string path) => _byAsset.Values.FirstOrDefault(graph => PathNow(graph) == path) is { } graph ? new ReadAgain(this, graph, path, ++graph.Readings) : null;

    /// <summary>Its file may have been moved since it was read.</summary>
    private string PathNow(Graph graph) => _files?.Assets.PathOf(graph.Asset) ?? graph.Path;

    private sealed class ReadAgain(Graphs graphs, Graph graph, string path, int number) : ReloadWork
    {
        // Described here, on the game's thread, and only read on the other.
        private readonly string _api = graphs.Api;
        private byte[] _file = [];
        private CompiledGraph? _compiled;

        public override void Read()
        {
            _file = graphs._files!.ReadBytes(path);
            _compiled = graphs.Compile(_file, _api);
        }

        public override bool Take(long until)
        {
            // A later one that was done first is what the file holds.
            if (graph.Taken > number) return true;
            graph.Taken = number;
            // The game's code came or changed meanwhile, and none of what was compiled for the older one would be linked again.
            if (graphs.Api != _api) _compiled = graphs.Compile(_file);
            return graphs.Take(graph, _file, _compiled!) ? true : throw new FormatException("it has a problem, which is said at its node");
        }
    }
}
