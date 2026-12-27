// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json.Nodes;
using Fluxion.Core.Graphics;

namespace Fluxion.MaterialGraphs;

/// <summary>What a graph's material is made into: a shader for what is worked out, and what a material's file says of the rest.</summary>
public sealed class WrittenMaterial
{
    /// <summary>The shader's whole text, as a file of the target's kind has it; null where numbers and pictures alone say what the material is.</summary>
    public string? Shader { get; internal init; }
    /// <summary>Which node each line of the shader is of, the first line at nought.</summary>
    public IReadOnlyList<GraphNode?> NodeOfLine { get; internal init; } = [];
    /// <summary>What the material's file says, by its keys.</summary>
    public IReadOnlyList<(string Key, JsonNode? Value)> Says { get; internal init; } = [];
    /// <summary>What the shader is given: its values and its pictures, by the names they have there.</summary>
    public IReadOnlyList<(string Name, JsonNode? Value)> ShaderValues { get; internal init; } = [];
    /// <summary>What each input of the surface comes to, by its name, where its kind has no keys of a material's file: the renderer has them in a table.
    /// What the shader says is not among them, nor a direction that nobody said.</summary>
    public IReadOnlyDictionary<string, PlainValue> Plain { get; internal init; } = new Dictionary<string, PlainValue>();
    public GraphNode? Surface { get; internal init; }
    /// <summary>What is wrong beside what the graph itself knows of.</summary>
    public IReadOnlyList<GraphProblem> Problems { get; internal init; } = [];
    /// <summary>The words of the engine's that the shader writes.</summary>
    public IReadOnlySet<string> Writes { get; internal init; } = new HashSet<string>();

    /// <summary>What a graph's own value is called in the shader.</summary>
    public IReadOnlyDictionary<GraphValue, string> Names { get; internal init; } = new Dictionary<GraphValue, string>();

    /// <summary>The words of a material's file that name its shader and what it gives that.</summary>
    public const string ShaderKey = "shader", ShaderValuesKey = "shader_values";

    /// <summary>Puts all of it into a material's file.</summary>
    /// <param name="shaderPath">What the shader is found by.</param>
    public void AddTo(JsonObject material, string shaderPath)
    {
        foreach (var (key, value) in Says) Put(material, key, value?.DeepClone());
        if (Shader is null) return;
        material[ShaderKey] = shaderPath;
        if (ShaderValues.Count == 0) return;
        var values = new JsonObject();
        foreach (var (name, value) in ShaderValues) values[name] = value?.DeepClone();
        material[ShaderValuesKey] = values;
    }

    /// <summary>Puts a value where its key says: <c>toon/shade_color</c> is the <c>shade_color</c> of what stands under <c>toon</c>.</summary>
    private static void Put(JsonObject thing, string key, JsonNode? value)
    {
        for (var end = key.IndexOf('/'); end >= 0; end = key.IndexOf('/'))
        {
            if (thing[key[..end]] is not JsonObject inner) thing[key[..end]] = inner = [];
            (thing, key) = (inner, key[(end + 1)..]);
        }
        thing[key] = value;
    }
}

/// <summary>What <see cref="GraphWriter"/> has to know of where a graph is.</summary>
public sealed record WriteOptions
{
    /// <summary>What the shader's first line calls the graph.</summary>
    public string Name { get; init; } = "a graph";
    /// <summary>The folder that the document names its pictures from.</summary>
    public string Folder { get; init; } = "";
    /// <summary>Finds a picture by its id, where the document has one, or by its path, and says what the material's file is to call it; null for one that is
    /// not there. All are there where nobody looks.</summary>
    public Func<string?, string, string?> Find { get; init; } = static (id, path) => id ?? path;
    /// <summary>Whether somebody changes the graph right now: each number is then given to the shader and not written into it, so that a number that is
    /// drawn compiles nothing.</summary>
    public bool IsBeingEdited { get; init; }
    /// <summary>Whether pictures of nodes are to be kept as files and not only to be looked at: every node can have one, what can be seen through stays so, and a way in space is
    /// its numbers.</summary>
    public bool IsForFiles { get; init; }
}
