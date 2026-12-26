// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Scripting;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

// A file that many entities are instances of is taken from the disk and gone through once for the scene that is opened.
public sealed partial class SceneReader
{
    /// <summary>A file, and what is found in it by going through it once: every instance of it after the first begins there.</summary>
    /// <param name="path">As <c>res://lamp.json</c>.</param>
    private sealed class SceneFile(string path)
    {
        private readonly Dictionary<(Uuid Uuid, InstanceSteps? Inner), InstanceSteps> _steps = [];

        public string Path { get; } = path;
        /// <summary>What makes its instances, for a model or another file that is no scene.</summary>
        public SceneInstancers.Make? Maker { get; init; }
        public byte[]? Text { get; set; }

        /// <summary>Whether it was gone through to its end and nothing was wrong: a fault is said of each instance.</summary>
        public bool IsFound { get; set; }
        public List<Found> Entities { get; } = [];
        public Dictionary<string, AssetId> AssetsByPath { get; } = new(StringComparer.Ordinal);
        /// <summary>The place of its one entity that hangs from nothing; null until it is looked for.</summary>
        public int? Root { get; set; }
        public bool? MayHaveLayers { get; set; }

        /// <summary>The script types it named, last first, each with its name as the file has it: a scene names few, many times each.</summary>
        public List<(ScriptType Type, byte[] Name)> ScriptTypes { get; } = [];
        /// <summary>The <see cref="Scripting.ScriptTypes.Changes"/> they were found at.</summary>
        public int ScriptTypesAt { get; set; }
        /// <summary>The names of scripts it gave that no code here has, each said once.</summary>
        public HashSet<string> UnknownScripts { get; } = [];

        /// <summary>The last instance that was marked as one of it: the next is mostly of the same files.</summary>
        public InstanceFile? AsInstance { get; set; }

        /// <summary>The steps to one of its entities, or to a part of an instance in it: the same for every instance of the file.</summary>
        public InstanceSteps StepsTo(Uuid uuid, InstanceSteps? inner)
        {
            if (!_steps.TryGetValue((uuid, inner), out var steps)) _steps[(uuid, inner)] = steps = InstanceSteps.Of(uuid, inner);
            return steps;
        }
    }

    /// <summary>The files read for the scene that is opened, by what the scenes call them; null until there is one.</summary>
    private Dictionary<string, SceneFile>? _files;
    /// <summary>The file this reads.</summary>
    private readonly SceneFile _file;

    private SceneFile FileOf(GameFiles files, string source)
    {
        if ((_files ??= new(StringComparer.Ordinal)).TryGetValue(source, out var known)) return known;
        var path = files.Assets.PathOf(source) ?? source;
        return _files[source] = new(path) { Maker = World.TryGetModule<SceneInstancers>(out var instancers) ? instancers.For(path) : null };
    }

    /// <summary>The reader of a file inside the one this reads.</summary>
    private SceneReader Inner(string source, SceneFile file, Uuid? instance = null, Fluxion.Ecs.EntityId into = default) =>
        new(World, _options, source, _spawned, _within, instance, into, file: file)
        {
            _links = _links, _missingParts = _missingParts, _hiding = _hiding, _files = _files, Scenes = Scenes,
        };

    /// <summary>The first reading of the file, where no instance before this one did it.</summary>
    private IEnumerable<float> FindOnce()
    {
        if (_file.IsFound) yield break;
        _found.Clear();
        var faults = _problems?.Count;
        foreach (var step in FindAll()) yield return step;
        _file.IsFound = _problems?.Count == faults;
    }

    /// <summary>The place of an instance's root: its one entity that hangs from nothing.</summary>
    private int RootOfFile()
    {
        if (_file.Root is { } known) return known;
        var faults = _problems?.Count;
        var root = RootOf(UuidsInFile());
        if (_problems?.Count == faults) _file.Root = root;
        return root;
    }

    /// <summary>The type a script's object says, looked for ahead of its fields: null when no script type has that name.</summary>
    private ScriptType? ScriptTypeOf(Utf8JsonReader item)
    {
        if (item.TokenType != JsonTokenType.StartObject || !Find(ref item, "type"u8) || item.TokenType != JsonTokenType.String)
            throw Wrong("", $"a script, which is an object that says its \"{Scene.ScriptTypeKey}\"");
        if (_file.ScriptTypesAt != ScriptTypes.Changes)
        {
            // The game's code was loaded again while the scene is on its way.
            _file.ScriptTypes.Clear();
            _file.ScriptTypesAt = ScriptTypes.Changes;
        }
        foreach (var (known, name) in _file.ScriptTypes)
            if (item.ValueTextEquals(name)) return known;
        var type = ScriptTypes.Find(item.GetString()!);
        if (type is not null) _file.ScriptTypes.Insert(0, (type, Encoding.UTF8.GetBytes(item.GetString()!)));
        return type;
    }
}
