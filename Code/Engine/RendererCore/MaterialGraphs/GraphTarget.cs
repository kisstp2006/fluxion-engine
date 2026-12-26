// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Graphics;

namespace Fluxion.MaterialGraphs;

/// <summary>A kind of graph files: what they are made into, and the engine's words for what a node takes from where it is drawn. A renderer has one for each
/// kind that it draws.</summary>
/// <param name="Ending">How its files end: <c>.mtlx</c>.</param>
/// <param name="Shader">The kind of shader files that it writes.</param>
/// <param name="MaterialEnding">The kind of material files that one is read as.</param>
public sealed record GraphTarget(string Ending, ShaderFileKind Shader, string MaterialEnding)
{
    private static readonly Lock Guard = new();
    private static volatile GraphTarget[] _all = [];

    /// <summary>The shader's words for each of them where a pixel is drawn; what is not there has none.</summary>
    public required IReadOnlyDictionary<GivenValue, string> InPixels { get; init; }
    /// <summary>The same where a corner is moved.</summary>
    public IReadOnlyDictionary<GivenValue, string> InCorners { get; init; } = new Dictionary<GivenValue, string>();

    /// <summary>Whether its shaders work with colours as an eye sees them, and not with as much light as there is; what a graph's end says may decide it.</summary>
    public Func<GraphNode?, bool> IsEncoded { get; init; } = static _ => false;

    /// <summary>Whether its graphs can have nodes of a kind: its shaders have the words that the kind reads.</summary>
    public bool Has(NodeKind kind)
    {
        if (kind.OnlyIn.Count > 0 && !kind.OnlyIn.Contains(Ending)) return false;
        foreach (var word in kind.Words)
            if (!HasWord(word)) return false;
        return true;
    }

    /// <summary>Whether the engine has something of a name in every shader of the kind: nothing of a graph can be called so.</summary>
    internal bool IsTaken(string name) => HasWord(name) || (_enginesNames ??= NamesOf(Shader)).Contains(name);

    private HashSet<string>? _enginesNames;

    /// <summary>What stands in the engine's part of a shader outside its functions, and the values of its uniform blocks.</summary>
    private static HashSet<string> NamesOf(ShaderFileKind kind)
    {
        var text = Encoding.UTF8.GetBytes(kind.EnginePart(ShaderFile.Read(kind, "", kind.Template)));
        var names = new HashSet<string>(StringComparer.Ordinal);
        var (depth, isBlock) = (0, false);
        foreach (var token in ShaderCompiler.ShaderCompiler.Tokenize(text))
        {
            if (token.Kind == ShaderCompiler.ShaderCompiler.TokenEof) break;
            var word = Encoding.UTF8.GetString(text.AsSpan((int)token.Offset, (int)token.Length));
            if (word is "{" or "(" or "[") depth++;
            else if (word is "}" or ")" or "]") depth--;
            else if (depth == 0 && word is "uniform") isBlock = true;
            else if (char.IsAsciiLetter(word[0]) && (depth == 0 || depth == 1 && isBlock)) names.Add(word);
            if (depth == 0 && word is "}") isBlock = false;
        }
        return names;
    }

    internal bool HasWord(string word)
    {
        foreach (var known in Shader.Words)
            if (known.Name == word) return true;
        return false;
    }

    /// <summary>What each renderer that is there draws.</summary>
    public static IReadOnlyList<GraphTarget> All => _all;

    public static GraphTarget? Of(string path) => Array.Find(_all, target => path.EndsWith(target.Ending, StringComparison.OrdinalIgnoreCase));

    public static void Add(GraphTarget target)
    {
        lock (Guard)
            if (!Array.Exists(_all, known => known.Ending == target.Ending)) _all = [.. _all, target];
    }
}
