// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Fluxion.Core.Files;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;

namespace Fluxion.MaterialGraphs;

/// <summary>The nodes that graphs are made of: the engine's, a plugin's, and the functions that a project keeps in shader files (<c>.fxs</c>). Any thread
/// reads it.</summary>
public sealed class NodeLibrary
{
    public const string OwnEnding = ".fxs";

    private static readonly Lock Guard = new();
    private static readonly List<Assembly> Assemblies = [typeof(NodeLibrary).Assembly];
    private static volatile NodeLibrary? _shared;

    private readonly Dictionary<string, NodeKind> _byName = new(StringComparer.Ordinal);
    private readonly List<NodeKind> _all = [];
    private readonly List<string> _faults = [];

    /// <summary>The nodes that every project has: the engine's and those of the plugins that said so.</summary>
    public static NodeLibrary Shared
    {
        get
        {
            if (_shared is { } known) return known;
            lock (Guard)
            {
                if (_shared is { } made) return made;
                var library = new NodeLibrary();
                foreach (var assembly in Assemblies) library.Add(assembly);
                return _shared = library;
            }
        }
    }

    /// <summary>Has graphs find the nodes that an assembly has among its resources, as files whose names end with <c>.fxs</c> and begin with the
    /// assembly's.</summary>
    public static void AddFrom(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        lock (Guard)
        {
            if (!Assemblies.Contains(assembly)) Assemblies.Add(assembly);
            _shared = null;
        }
    }

    /// <summary>Every kind, in the order of its files.</summary>
    public IReadOnlyList<NodeKind> All => _all;

    /// <summary>What is wrong with the files, whose nodes are left out.</summary>
    internal IReadOnlyList<string> Faults => _faults;

    public NodeKind? Find(string name) => _byName.GetValueOrDefault(name);

    /// <summary>The ends that a kind of graphs can have, the first of them the usual one.</summary>
    public IEnumerable<NodeKind> EndsOf(GraphTarget target) => _all.Where(kind => kind.IsEnd && target.Has(kind));

    private void Add(Assembly assembly)
    {
        var prefix = assembly.GetName().Name + ".Nodes.";
        foreach (var name in assembly.GetManifestResourceNames().Where(name => name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith(OwnEnding, StringComparison.Ordinal)).Order(StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            Add(NodeFile.Read(name[prefix.Length..], reader.ReadToEnd(), isOwn: false));
        }
    }

    internal void Add(NodeFile file)
    {
        foreach (var fault in file.Faults)
        {
            _faults.Add($"{file.Name}:{fault}");
            // A plugin's file that is wrong takes none of the others with it.
            Log.Error($"the nodes of material graphs: {_faults[^1]}");
        }
        foreach (var kind in file.Kinds)
        {
            if (_byName.TryAdd(kind.Name, kind)) _all.Add(kind);
            else if (_byName[kind.Name] is { } first && first.File == kind.File)
            {
                _all[_all.IndexOf(first)] = _byName[kind.Name] = first.And(kind);
            }
        }
    }
}

/// <summary>The functions of a project's own shader files as nodes: each file is read when a graph first names it. Any thread asks.</summary>
public sealed class OwnNodes(GameFiles files)
{
    /// <summary>Each file as it was when it last had no mistake, for all who read them. While one is written it has mistakes most of the time, and what is made
    /// of it goes on being drawn, as with a shader that a person wrote.</summary>
    private static readonly ConditionalWeakTable<GameFiles, ConcurrentDictionary<string, NodeFile>> LastGood = [];

    private readonly Lock _guard = new();
    private readonly ConcurrentDictionary<string, NodeFile> _good = LastGood.GetValue(files, static _ => new(StringComparer.Ordinal));
    private readonly Dictionary<string, (IReadOnlyList<NodeKind> Kinds, IReadOnlyList<ShaderFault> Faults)> _read = new(StringComparer.Ordinal);
    private readonly HashSet<string> _asked = new(StringComparer.Ordinal);

    /// <summary>The node that a function of a file is, and what is wrong with the file; the file's only one where no function is named. Where the file has a
    /// mistake by now, the node is the one that it was without.</summary>
    /// <param name="file">Its path or its id.</param>
    public (NodeKind? Kind, IReadOnlyList<ShaderFault> Faults) Find(string file, string? function)
    {
        var path = files.Assets.PathOf(file) ?? file;
        (IReadOnlyList<NodeKind> Kinds, IReadOnlyList<ShaderFault> Faults) read;
        lock (_guard)
        {
            _asked.Add(path);
            if (!_read.TryGetValue(path, out read))
            {
                if (!files.TryReadBytes(path, out var bytes)) return (null, []);
                _read[path] = read = Read(path, System.Text.Encoding.UTF8.GetString(bytes));
            }
        }
        return (function is null ? read.Kinds.FirstOrDefault() : read.Kinds.FirstOrDefault(kind => kind.Function == function || kind.Name == function), read.Faults);
    }

    private (IReadOnlyList<NodeKind> Kinds, IReadOnlyList<ShaderFault> Faults) Read(string path, string text)
    {
        _good.TryGetValue(path, out var good);
        if (good?.Text == text) return (good.Kinds, good.Faults);
        var now = NodeFile.Read(path, text, isOwn: true);
        if (now.Faults.Any(static fault => fault.IsFault)) return (good?.Kinds ?? now.Kinds, now.Faults);
        _good[path] = now;
        return (now.Kinds, now.Faults);
    }

    /// <summary>The files that were asked for, by their paths, those that are not there with them.</summary>
    public IReadOnlyCollection<string> Files
    {
        get
        {
            lock (_guard) return [.. _asked];
        }
    }

    /// <summary>What people know a file by: its path in the project.</summary>
    internal string NameOf(string file) => files.Assets.PathOf(file) ?? file;

    /// <summary>Every node of a file.</summary>
    public IReadOnlyList<NodeKind> AllOf(string file)
    {
        Find(file, null);
        lock (_guard) return _read.TryGetValue(files.Assets.PathOf(file) ?? file, out var read) ? read.Kinds : [];
    }

    /// <summary>Has a file that changed read again.</summary>
    public void Forget(string path)
    {
        lock (_guard) _read.Remove(path);
    }
}
