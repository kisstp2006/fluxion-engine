// SPDX-License-Identifier: MIT OR Apache-2.0
// The kinds of JSON files of an assembly: each [AssetFields] class with a
// reader and a writer for its keys, one for each class it has a group of keys
// in. They stand in classes of their own beside the registration.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Fluxion.Core.Generators;

public sealed partial class PluginGenerator
{
    private const string AssetFieldsName = "Fluxion.Core.Assets.AssetFieldsAttribute";
    private const string AssetGroupName = "Fluxion.Core.Assets.AssetGroupAttribute";
    private const string NotInFilesName = "Fluxion.Core.Assets.NotInFilesAttribute";
    private const string SavedWithName = "Fluxion.Core.Assets.SavedWithAttribute";
    private const string ReadsOwnKeysName = "Fluxion.Core.Assets.IReadsOwnKeys";
    private const string SavedAsName = "Fluxion.Ecs.SavedAsAttribute";
    private const string HandleName = "Fluxion.Core.Resources.Handle<T>";
    private const string JsonKind = "global::System.Text.Json.JsonValueKind";

    /// <summary>A property or a field that files have a key for.</summary>
    private sealed record KeyedMember(ISymbol Symbol, string Key, ITypeSymbol Type, NullableAnnotation Annotation)
    {
        public string Name => Symbol.Name;
        public INamedTypeSymbol? Group => Type is INamedTypeSymbol named && AttributeOf(named, AssetGroupName) != null ? named : null;
        /// <summary>What a <c>Handle&lt;T&gt;</c> is of; null for any other.</summary>
        public ITypeSymbol? Asset => Type is INamedTypeSymbol { IsGenericType: true } handle && handle.OriginalDefinition.ToDisplayString() == HandleName ? handle.TypeArguments[0] : null;
    }

    private static Part DescribeAsset(INamedTypeSymbol type, AttributeData attribute, string typeName, string space, Location? where)
    {
        Part Wrong(string problem) => new(Kind.Asset, typeName, space, "", problem, where);
        if (Unreachable(type) is { } hidden) return Wrong($"{hidden} is private or protected");
        if (!type.InstanceConstructors.Any(made => made.Parameters.Length == 0 && made.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal))
            return Wrong("what a file is read into needs a constructor that takes nothing");
        if (attribute.ConstructorArguments.Length < 2 || attribute.ConstructorArguments[0].Value is not string kind) return Wrong("[AssetFields] says no kind of files");
        var endings = attribute.ConstructorArguments[1].Values.Select(ending => ending.Value as string).OfType<string>().ToList();
        if (endings.FirstOrDefault(ending => !ending.StartsWith(".", StringComparison.Ordinal)) is { } bare) return Wrong($"an ending begins with a dot, and {bare} does not");
        var classes = new Dictionary<string, string>();
        if (DescribeKeys(type, classes) is { } problem) return Wrong(problem);
        var keys = KeysClass(type);
        var code = $"new {Assets}AssetFieldsDescriptor(typeof({typeName}), {Literal(kind)}, {Array("string", endings.Select(Literal))}, __FLUXION_PLUGIN__, {HintsOf(type)}, "
                 + $"{keys}.All, static () => new {typeName}(), static (target, json, reader) => {keys}.Read(({typeName})target, json, \"\", reader), "
                 + $"static (target, writer, names) => {keys}.Write(({typeName})target, writer, names), static (from, to) => {keys}.Copy(({typeName})from, ({typeName})to))";
        return new(Kind.Asset, typeName, space, code, null, where) { Classes = classes };
    }

    private static string KeysClass(INamedTypeSymbol type) => "KeysOf_" + new string(type.ToDisplayString().Select(letter => char.IsLetterOrDigit(letter) ? letter : '_').ToArray());

    /// <summary>The members files have keys for: what is public and can be set, with the groups, and what says its key itself.</summary>
    private static List<KeyedMember> KeyedMembers(INamedTypeSymbol type)
    {
        var members = new List<KeyedMember>();
        foreach (var symbol in type.GetMembers())
        {
            if (symbol.IsStatic || symbol.IsImplicitlyDeclared || AttributeOf(symbol, NotInFilesName) != null) continue;
            var (held, annotation, isSet) = symbol switch
            {
                IPropertySymbol { IsIndexer: false, GetMethod: not null } property => (property.Type, property.NullableAnnotation, property.SetMethod is { IsInitOnly: false } set && set.DeclaredAccessibility >= property.DeclaredAccessibility),
                IFieldSymbol field => (field.Type, field.NullableAnnotation, !field.IsReadOnly && !field.IsConst),
                _ => (null, NullableAnnotation.None, false),
            };
            if (held == null) continue;
            var saved = AttributeOf(symbol, SavedAsName)?.ConstructorArguments.FirstOrDefault().Values.FirstOrDefault().Value as string;
            if (saved == null && symbol.DeclaredAccessibility != Accessibility.Public) continue;
            var member = new KeyedMember(symbol, saved ?? SnakeCase(symbol.Name), held, annotation);
            if (isSet || member.Group != null) members.Add(member);
        }
        return members;
    }

    /// <summary>Writes the class that reads and writes the keys of <paramref name="type"/>, and those of its groups; what is wrong, or null.</summary>
    private static string? DescribeKeys(INamedTypeSymbol type, Dictionary<string, string> classes)
    {
        var (typeName, className) = (TypeOf(type), KeysClass(type));
        if (classes.ContainsKey(className)) return null;
        classes[className] = "";
        var members = KeyedMembers(type);
        if (members.GroupBy(member => member.Key).FirstOrDefault(same => same.Count() > 1) is { } twice) return $"{type.Name} has the key {twice.Key} twice";
        var taken = new HashSet<string>(members.Select(member => member.Key));
        var readsOwn = type.AllInterfaces.Any(implemented => implemented.ToDisplayString() == ReadsOwnKeysName);
        var fields = new List<string>();
        var reads = new StringBuilder();
        var writes = new StringBuilder();
        var copies = new StringBuilder();
        var needsUsual = false;
        foreach (var member in members)
        {
            var (key, path, target) = (Literal(member.Key), $"within + {Literal(member.Key)}", "target." + member.Name);
            var passedOver = $"reader.PassedOver({path}, value);";
            string? read, write, inside = null;
            if (member.Group is { } group)
            {
                if (DescribeKeys(group, classes) is { } problem) return problem;
                inside = $"{KeysClass(group)}.All";
                read = $"if (value.ValueKind == {JsonKind}.Object) {KeysClass(group)}.Read({target}, value, {path} + \"/\", reader); else {passedOver}";
                write = $"writer.WriteStartObject({key}); {KeysClass(group)}.Write({target}, writer, names); writer.WriteEndObject();";
                copies.AppendLine($"            {KeysClass(group)}.Copy(from.{member.Name}, to.{member.Name});");
            }
            else if (member.Asset is { } asset)
            {
                var take = $"reader.Take<{TypeOf(asset)}>({path}, asset, made => {target} = made);";
                write = $"writer.WriteString({key}, names.NameOf({target}));";
                var saidWith = AttributeOf(member.Symbol, SavedWithName)?.ConstructorArguments.Select(argument => argument.Value as string ?? "").ToList();
                if (saidWith == null) read = $"var asset = value; {take}";
                else
                {
                    var (with, holder) = (saidWith[0], saidWith[1]);
                    var beside = type.GetMembers(holder).FirstOrDefault();
                    if ((beside as IPropertySymbol)?.Type is not { } besideType || TakeOf(besideType, "target." + holder) is not { } takeBeside || WriteOf(besideType, "target." + holder, with) is not { } writeBeside)
                        return $"{type.Name}.{member.Name} is saved with {holder}, which is no property of a kind that files hold";
                    var named = SnakeCase(asset.Name);
                    needsUsual = true;
                    copies.AppendLine($"            to.{holder} = from.{holder};");
                    inside = $"new {Assets}AssetField[] {{ new({Literal(with)}, {Literal(holder)}, typeof({TypeOf(besideType)}), {HintsOf(beside!)}) }}";
                    write = $"var name = names.NameOf({target}); if (name is null || target.{holder} == Usual.{holder}) writer.WriteString({key}, name); "
                          + $"else {{ writer.WriteStartObject({key}); writer.WriteString({Literal(named)}, name); {writeBeside} writer.WriteEndObject(); }}";
                    read = $"if (!{Assets}AssetFieldsReader.TrySplit(value, {Literal(named)}, {Literal(with)}, out var asset, out var said)) {passedOver} "
                         + $"else {{ target.{holder} = Usual.{holder}; if (said is {{ }} more) {{ value = more; {takeBeside} else reader.PassedOver({path} + {Literal("/" + with)}, value); }} {take} }}";
                }
            }
            else
            {
                read = ReadOf(member.Type, member.Annotation, target, passedOver);
                write = WriteOf(member.Type, target, member.Key);
            }
            if (read == null || write == null) return $"{type.Name}.{member.Name} is a {member.Type.Name}, which such a file does not hold; [NotInFiles] leaves it out";
            if (member.Group == null) copies.AppendLine($"            to.{member.Name} = from.{member.Name};");
            fields.Add($"new {Assets}AssetField({key}, {Literal(member.Name)}, typeof({TypeOf(member.Type)}), {HintsOf(member.Symbol)}){(inside == null ? "" : $" {{ Fields = {inside} }}")}");
            reads.AppendLine($"                case {key}:");
            // The key it has now goes before one it had, and a former one that is another member's by now is that member's.
            foreach (var former in FormerNames.Of(member.Symbol).Select(SnakeCase).Where(former => !taken.Contains(former)))
                reads.AppendLine($"                case {Literal(former)} when !json.TryGetProperty({key}, out _):");
            reads.AppendLine($"                {{ {read} break; }}");
            writes.AppendLine($"            {{ {write} }}");
        }
        var other = "reader.Unknown(within + entry.Name, value);";
        if (readsOwn) other = $"if (!(({Assets}IReadsOwnKeys)target).TryRead(entry.Name, value, within + entry.Name, reader)) {other}";
        var all = $"{Array(Assets + "AssetField", fields)}";
        classes[className] = $$"""
                private static class {{className}}
                {
            {{(needsUsual ? $"        private static {typeName} _usual;\n        // Made when it is first asked for: its class may ask for these keys as it starts.\n        private static {typeName} Usual => _usual ??= new();\n\n" : "")}}        internal static readonly global::System.Collections.Generic.IReadOnlyList<{{Assets}}AssetField> All = {{(readsOwn ? $"[.. {all}, .. {Assets}AssetFieldsReader.OwnOf<{typeName}>()]" : all)}};

                    internal static void Read({{typeName}} target, global::System.Text.Json.JsonElement json, string within, {{Assets}}AssetFieldsReader reader)
                    {
                        foreach (var entry in json.EnumerateObject())
                        {
                            var value = entry.Value;
                            switch (entry.Name)
                            {
            {{reads}}                case {{Assets}}JsonWithBases.BaseKey when within.Length == 0: break;
                            default: {{other}} break;
                            }
                        }
                    }

                    internal static void Write({{typeName}} target, global::System.Text.Json.Utf8JsonWriter writer, {{Assets}}AssetNames names)
                    {
            {{writes}}{{(readsOwn ? $"            (({Assets}IReadsOwnKeys)target).WriteOwn(writer, names);\n" : "")}}        }

                    internal static void Copy({{typeName}} from, {{typeName}} to)
                    {
            {{copies}}{{(readsOwn ? $"            (({Assets}IReadsOwnKeys)to).CopyOwn(from);\n" : "")}}        }
                }
            """;
        return null;
    }
}
