// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Text;
using Fluxion.ShaderCompiler;

namespace Fluxion.MaterialGraphs;

/// <summary>Names of a graph's nodes and values made into names that its shader can have.</summary>
/// <param name="isEngines">Whether the engine has something of a name in every such shader.</param>
internal sealed class ShaderNames(Func<string, bool> isEngines)
{
    private static readonly ConcurrentDictionary<string, bool> Free = new(StringComparer.Ordinal);

    private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal);

    /// <summary>Everything in the shader that has a name, and who gave it.</summary>
    public Dictionary<string, string> Taken { get; } = new(StringComparer.Ordinal);

    /// <summary>Asks the compiler whether things can be called so, all at once: it refuses words of the language and of those that it writes, and it alone
    /// knows them all.</summary>
    public static void Ask(IEnumerable<string> names)
    {
        var asked = names.Select(Clean).Where(static name => !Free.ContainsKey(name)).Distinct(StringComparer.Ordinal).ToList();
        if (asked.Count == 0) return;
        var text = new StringBuilder("void tried() {\n");
        foreach (var name in asked) text.Append($"float {name} = 0.0;\n");
        // Where one of them cannot be, each is asked for alone when its turn comes.
        if (!IsRight(text.Append("}\n").ToString())) return;
        foreach (var name in asked) Free.TryAdd(name, true);
    }

    private static bool IsRight(string text) => ShaderCompiler.ShaderCompiler.Compile(text, new ShaderOptions { Targets = ShaderTargets.None, Library = true, Describe = true }).Problems.Length == 0;

    private static bool IsFree(string name) => Free.GetOrAdd(name, static name => IsRight($"float tried(float {name}) {{ return {name}; }}"));

    /// <summary>A name like <paramref name="wanted"/> that is free and not taken yet, and takes it.</summary>
    public string Take(string wanted)
    {
        var plain = Clean(wanted);
        var name = plain;
        // Of many with one name each goes on from where the last one was free.
        for (var number = _numbers.GetValueOrDefault(plain, 2); Taken.ContainsKey(name) || isEngines(name) || !IsFree(name); number++)
        {
            name = $"{plain.TrimEnd('_')}_{number}";
            _numbers[plain] = number;
        }
        Taken.Add(name, "");
        return name;
    }

    private static string Clean(string wanted)
    {
        if (wanted.Length > 0 && !char.IsAsciiDigit(wanted[0]) && !wanted.AsSpan().ContainsAnyExcept(GraphTypes.PartOfName) && !wanted.Contains("__", StringComparison.Ordinal)) return wanted;
        var clean = new StringBuilder(wanted.Length + 1);
        if (wanted.Length == 0 || char.IsAsciiDigit(wanted[0])) clean.Append('_');
        // Two strokes beside each other are refused by GLSL.
        foreach (var letter in wanted)
            if (char.IsAsciiLetterOrDigit(letter)) clean.Append(letter);
            else if (clean.Length == 0 || clean[^1] != '_') clean.Append('_');
        return clean.ToString();
    }
}
