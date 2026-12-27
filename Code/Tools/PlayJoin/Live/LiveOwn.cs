// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.PlayJoin.Live;

/// <summary>What the scripts of a running thing hold beside the fields a scene has: counters, timers, whom they follow. It is only for reading, as words.</summary>
internal static class LiveOwn
{
    private const string Trimmed = "a game that is played from the editor is not trimmed: what is missing in one that is, is not shown";
    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>An object for each script, in the scripts' order, of the names in the code and what they hold.</summary>
    public static string Of(Entity thing)
    {
        var all = new JsonArray();
        foreach (var script in thing.Scripts)
        {
            // The fields of one that nothing can make are told nowhere else.
            var saved = (script.ScriptType.CanCreate ? script.ScriptType.Fields : []).Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
            var fields = new JsonObject();
            foreach (var field in FieldsOf(script.GetType()))
                if (NameOf(field) is { } name && !saved.Contains(name)) fields[name] = Words(field, script);
            all.Add((JsonNode)fields);
        }
        return all.ToJsonString(Relaxed);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Trimmed)]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = Trimmed)]
    private static IEnumerable<FieldInfo> FieldsOf(Type? type)
    {
        for (; type is not null && type != typeof(Script); type = type.BaseType)
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) yield return field;
    }

    /// <summary>The field's name, or that of the property it is behind; null for what only the compiler knows.</summary>
    private static string? NameOf(FieldInfo field) =>
        !field.Name.StartsWith('<') ? field.Name : field.Name.IndexOf(">k__BackingField", StringComparison.Ordinal) is > 1 and var end ? field.Name[1..end] : null;

    private static string Words(FieldInfo field, Script script)
    {
        const int MostLetters = 200;
        string words;
        try
        {
            words = field.GetValue(script) switch
            {
                null => "none",
                string text => text,
                ICollection list => $"{list.Count} in it",
                Delegate => "a handler",
                IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
                var other => other.ToString() ?? "",
            };
        }
        catch (Exception fault)
        {
            // Its own ToString.
            words = fault.GetType().Name;
        }
        return words.Length <= MostLetters ? words : words[..MostLetters] + "…";
    }
}
