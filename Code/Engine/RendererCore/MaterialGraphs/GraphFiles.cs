// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.SceneText;

namespace Fluxion.MaterialGraphs;

/// <summary>Has a kind of graph files read as the material files and the shaders that they are made into: <c>res://paint.mtlx#Red</c> is a material by its
/// name, <c>res://paint.mtlx</c> the first of them, and <c>res://paint.mtlx#Red.shader3d</c> the shader of one. So whatever wears a material wears a graph,
/// and a material of the project's own goes on from one. A renderer has a class for each kind that it draws.</summary>
public abstract class GraphFiles : InnerFiles
{
    protected abstract GraphTarget Target { get; }

    public override IReadOnlyList<string> Endings => [Target.Ending];

    public override string? EndingOf(string part) => IsShader(part) ? Target.Shader.Ending : Target.MaterialEnding;

    public override OpenedFile Open(GameFiles files, string path) => new Document(this, files, path);

    /// <summary>What a material's file says of a surface that the renderer has a table for; more is put into it. As it is, nothing.</summary>
    /// <param name="notes">Told what of the surface has no place there.</param>
    protected virtual JsonObject Said(GraphMaterial material, WrittenMaterial written, List<string> notes) => [];

    private bool IsShader(string part) => part.EndsWith(Target.Shader.Ending, StringComparison.OrdinalIgnoreCase);

    private sealed class Document : OpenedFile
    {
        private readonly GraphFiles _kind;
        private readonly GameFiles _files;
        private readonly string _path;
        private readonly MaterialGraph _graph;
        private readonly Dictionary<GraphMaterial, WrittenMaterial> _written = [];

        public Document(GraphFiles kind, GameFiles files, string path)
        {
            (_kind, _files, _path) = (kind, files, path);
            var own = new OwnNodes(files);
            _graph = MaterialGraph.Read(MarkupText.Read(files.ReadBytes(path), path), kind.Target, own);
            MadeOf = [.. own.Files];
            if (_graph.Root.Name != GraphWords.Document) throw new InvalidDataException($"it is no document of materials: its first element is <{_graph.Root.Name}>");
            foreach (var problem in _graph.Problems)
                if (problem.Node is null) Log.Warning($"{path}:{problem}");
            if (_graph.Materials.Count == 0) throw new InvalidDataException("no material is in it");
        }

        public override IReadOnlyCollection<string> MadeOf { get; }

        public override byte[]? Read(string part)
        {
            var name = _kind.IsShader(part) ? part[..^_kind.Target.Shader.Ending.Length] : part;
            if (_graph.Material(name) is not { } material) return null;
            var written = Written(material);
            if (part.Length != name.Length) return written.Shader is { } shader ? Encoding.UTF8.GetBytes(shader) : null;
            var notes = new List<string>();
            var said = _kind.Said(material, written, notes);
            foreach (var note in notes) Log.Warning($"{_path}: {note}");
            written.AddTo(said, $"{_path}{AssetDatabase.PartSeparator}{material.Name}{_kind.Target.Shader.Ending}");
            return JsonSerializer.SerializeToUtf8Bytes(said, GraphJson.Default.JsonObject);
        }

        private WrittenMaterial Written(GraphMaterial material)
        {
            if (_written.TryGetValue(material, out var known)) return known;
            var written = _written[material] = GraphWriter.Write(_graph, material, new()
            {
                Name = _path[(_path.LastIndexOf('/') + 1)..], Folder = DocumentPaths.FolderOf(_path), IsBeingEdited = _files.IsLaid(_path), Find = Find,
            });
            var nodes = _graph.NodesOf(material);
            foreach (var problem in _graph.Problems.Where(problem => problem.Node is { } node && nodes.Contains(node)).Concat(written.Problems)) Log.Warning($"{_path}:{problem}");
            return written;
        }

        /// <summary>A picture by its id, where the project has it, and else by its path: whoever reads the material says that it is not there, and
        /// looks again once it is.</summary>
        private string? Find(string? id, string path) =>
            id is not null && _files.Assets.PathOf(id) is not null ? id : path.Length == 0 ? id : _files.Assets.TryFindId(path, out var found) ? found.ToString() : path;
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(JsonObject))]
internal sealed partial class GraphJson : System.Text.Json.Serialization.JsonSerializerContext;
