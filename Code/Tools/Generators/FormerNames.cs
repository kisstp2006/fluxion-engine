// SPDX-License-Identifier: MIT OR Apache-2.0
// The names [FormerName] says a type, a field or an enum's member had, for
// the generated code that reads scenes: a key it also takes, a name it also
// knows a member by. Two types of one kind that say they had one name are an
// error, as only one of them could be read by it.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using static Fluxion.Core.Generators.SceneGenerator;

namespace Fluxion.Core.Generators;

internal static class FormerNames
{
    public const string AttributeName = "Fluxion.Core.Scripting.FormerNameAttribute";

    /// <summary>The highest value an enum's member is found by in the array of names, where the values have gaps.</summary>
    private const int HighestWithGaps = 255;

    public static readonly DiagnosticDescriptor ClaimedTwice = new(
        "FXCORE008", "A former name two types claim", "{0} and {1} both say they were called \"{2}\", and what was saved under it can be read as one of them only",
        "Fluxion.Core", DiagnosticSeverity.Error, isEnabledByDefault: true);

    public static IReadOnlyList<string> Of(ISymbol symbol)
    {
        if (AttributeOf(symbol, AttributeName) is not { ConstructorArguments.Length: 1 } attribute) return [];
        var names = attribute.ConstructorArguments[0];
        return names.Kind == TypedConstantKind.Array && !names.IsNull ? [.. names.Values.Select(name => name.Value as string).OfType<string>()] : [];
    }

    /// <summary>The condition that the reader is at the key <paramref name="key"/>, or at one <paramref name="field"/>
    /// had before. A key a field of its type has now, one of <paramref name="taken"/>, is that field's.</summary>
    public static string IsAt(string key, ISymbol field, bool snakeCase, ICollection<string> taken)
    {
        var condition = new StringBuilder($"json.ValueTextEquals({Literal(key)}u8)");
        foreach (var name in Of(field))
            if ((snakeCase ? SnakeCase(name) : name) is var former && !taken.Contains(former)) condition.Append($" || json.ValueTextEquals({Literal(former)}u8)");
        return condition.ToString();
    }

    /// <summary>A type's former names on one line, for a description that is compared by its text.</summary>
    public static string Joined(ISymbol type) => string.Join(",", Of(type));

    /// <summary>Declares what a scene calls an enum's members: the array <paramref name="names"/>, by their values, empty
    /// where no member has one. Gives what follows it in a call that reads a member: nothing, or another array of the names
    /// read beside those, with their values, which are the ones members had before and those of members further on.</summary>
    public static string DeclareMembers(StringBuilder declarations, string names, INamedTypeSymbol type)
    {
        var members = type.GetMembers().OfType<IFieldSymbol>().Where(member => member.HasConstantValue).ToList();
        var highest = Math.Max(HighestWithGaps, members.Count - 1);
        var byValue = new List<string>();
        var others = new List<string>();
        foreach (var member in members)
        {
            var value = member.ConstantValue is ulong large ? unchecked((long)large) : Convert.ToInt64(member.ConstantValue);
            var name = SnakeCase(member.Name);
            if (value < 0 || value > highest || value < byValue.Count && byValue[(int)value].Length > 0) others.Add($"({Literal(name)}, {value}L)");
            else
            {
                while (byValue.Count <= value) byValue.Add("");
                byValue[(int)value] = name;
            }
            others.AddRange(Of(member).Select(former => $"({Literal(SnakeCase(former))}, {value}L)"));
        }
        declarations.AppendLine($"    private static readonly string[] {names} = [{string.Join(", ", byValue.Select(Literal))}];");
        if (others.Count == 0) return "";
        declarations.AppendLine($"    private static readonly (string, long)[] Other{names} = [{string.Join(", ", others)}];");
        return ", Other" + names;
    }

    /// <summary>Says each former name that two of <paramref name="types"/> claim.</summary>
    public static void Check(SourceProductionContext output, IEnumerable<(string Type, string FormerNames, Location? Where)> types)
    {
        var claimed = new Dictionary<string, string>();
        foreach (var (type, names, where) in types)
            foreach (var name in names.Split([','], StringSplitOptions.RemoveEmptyEntries))
                if (!claimed.TryGetValue(name, out var other)) claimed[name] = type;
                else if (other != type) output.ReportDiagnostic(Diagnostic.Create(ClaimedTwice, where, type, other, name));
    }
}
