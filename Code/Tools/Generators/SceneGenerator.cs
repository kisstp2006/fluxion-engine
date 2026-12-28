// SPDX-License-Identifier: MIT OR Apache-2.0
// How a scene holds each [Component] struct, written at compile time: a
// reader of the fields a scene gives and a writer of the fields that do not
// hold their defaults, under the names its save has (the [SavedAs] names, the
// snake-case ones, or the field's own), handed to the engine by a module
// initializer. An entity is written by its UUID, an asset by its id, a
// resource by the id of its asset, a value a plugin gives out by its name
// (ISceneNamed), an enum by its member's name, a nested struct whole, a list up
// to its last item that is not its default's, a name kept in bytes as text. A
// field no scene can hold leaves its component out of scenes, with a warning
// that says why.
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;

namespace Fluxion.Core.Generators;

[Generator(LanguageNames.CSharp)]
public sealed class SceneGenerator : IIncrementalGenerator
{
    /// <summary>FNV-1a's start and multiplier.</summary>
    private const uint HashStart = 2166136261u, HashPrime = 16777619u;
    private const string ComponentName = "Fluxion.Ecs.ComponentAttribute";
    private const string SavedAsName = "Fluxion.Ecs.SavedAsAttribute";
    private const string InlineArrayName = "System.Runtime.CompilerServices.InlineArrayAttribute";
    private const string EntityName = "Fluxion.Ecs.EntityId";
    private const string AssetIdName = "Fluxion.Core.Assets.AssetId";
    private const string HandleName = "Fluxion.Core.Resources.Handle<T>";
    private const string SceneNamedName = "Fluxion.Core.Scenes.ISceneNamed<TSelf>";
    private const string Scenes = "global::Fluxion.Core.Scenes.";
    private const string Unsafe = "global::System.Runtime.CompilerServices.Unsafe";
    private const int MostDepth = 8;

    private static readonly DiagnosticDescriptor LeftOut = new(
        "FXCORE003", "A component no scene can hold", "{0} is left out of scenes: {1}",
        "Fluxion.Core", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private sealed record Described(string TypeName, string Name, string? Read, string? Write, string Extra, string Hints, string Fields, string Former,
        string? Problem, Location? Where);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var components = context.SyntaxProvider.ForAttributeWithMetadataName(ComponentName,
            static (node, _) => true, static (attributed, token) => Describe(attributed, token));
        context.RegisterSourceOutput(components.Collect(), static (output, all) => Emit(output, all));
    }

    /// <summary>What writes one component: its methods' bodies, and the accessors and names they use.</summary>
    private sealed class Writing(int number)
    {
        public readonly StringBuilder Read = new();
        public readonly StringBuilder Write = new();
        public readonly StringBuilder Extra = new();
        public readonly int Number = number;
        public int Locals;
        public string? Problem;
    }

    private static Described? Describe(GeneratorAttributeSyntaxContext attributed, CancellationToken token)
    {
        if (attributed.TargetSymbol is not INamedTypeSymbol type || type.IsGenericType) return null;
        var where = type.Locations.FirstOrDefault();
        var typeName = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        for (var outer = type; outer != null; outer = outer.ContainingType)
            if (outer.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected) return null;
        string? givenName = null;
        var snakeCase = false;
        foreach (var argument in attributed.Attributes[0].NamedArguments)
        {
            if (argument.Key == "Name") givenName = argument.Value.Value as string;
            else if (argument.Key == "SnakeCaseFields") snakeCase = argument.Value.Value is true;
        }
        var name = givenName ?? FullName(type);
        var writing = new Writing(StableNumber(typeName));
        WriteFields(writing, type, "value", "defaults", snakeCase, compare: true, depth: 0);
        return writing.Problem != null
            ? new Described(typeName, name, null, null, "", "", "", "", writing.Problem, where)
            : new Described(typeName, name, writing.Read.ToString(), writing.Write.ToString(), writing.Extra.ToString(), ApiGenerator.HintsOf(type) ?? "null",
                            ListFields(type, snakeCase), FormerNames.Joined(type), null, where);
    }

    /// <summary>The component's fields for an inspector, each as a scene keys it (a struct saved as several keys by all
    /// of them), with its doc and hints.</summary>
    private static string ListFields(INamedTypeSymbol type, bool snakeCase)
    {
        var fields = new StringBuilder();
        foreach (var field in Fields(type))
        {
            fields.Append(", ");
            var inside = new StringBuilder();
            ListInside(inside, field.Type, "", snakeCase, 0);
            AppendField(fields, string.Join(", ", KeysOf(field, snakeCase)), NameOf(field), field.Type, HintsIn(field), inside.ToString());
        }
        return fields.ToString();
    }

    private static string? HintsIn(IFieldSymbol field) => ApiGenerator.HintsOf(field.AssociatedSymbol ?? field);

    private static void AppendField(StringBuilder fields, string key, string name, ITypeSymbol type, string? hints, string inside)
    {
        fields.Append("new ").Append(Scenes).Append("SceneField(").Append(Literal(key)).Append(", ").Append(Literal(name)).Append(", typeof(")
              .Append(TypeOf(type)).Append("), ").Append(hints ?? "global::Fluxion.Core.Scripting.FieldHints.None").Append(')');
        var isNamed = IsSavedByName(type);
        if (!isNamed && inside.Length == 0) return;
        fields.Append(" { ");
        if (isNamed) fields.Append("IsNamed = true, ");
        if (inside.Length > 0) fields.Append("Inside = [").Append(inside).Append(']');
        fields.Append(" }");
    }

    /// <summary>What is inside a struct or a list and is more than its numbers say, by its path from there: <c>turn</c>, <c>[].turn</c>.</summary>
    private static void ListInside(StringBuilder inside, ITypeSymbol type, string path, bool snakeCase, int depth)
    {
        if (depth > MostDepth || type is not INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } named || IsSavedByName(type)) return;
        if (AttributeOf(named, InlineArrayName) != null)
        {
            List(path + "[]", "", Fields(named).First().Type, null);
            return;
        }
        foreach (var field in Fields(named))
            if (KeysOf(field, snakeCase) is { Count: 1 } keys)
                List(path.Length == 0 ? keys[0] : path + "." + keys[0], NameOf(field), field.Type, HintsIn(field));

        void List(string at, string name, ITypeSymbol of, string? hints)
        {
            if (hints != null || of is INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None }) AppendField(inside, at, name, of, hints, "");
            else return;
            inside.Append(", ");
            ListInside(inside, of, at, snakeCase, depth + 1);
        }
    }

    /// <summary>A number of the type's name, the same in every build: what its methods are told apart by.</summary>
    internal static int StableNumber(string text)
    {
        var hash = HashStart;
        foreach (var letter in text) hash = (hash ^ letter) * HashPrime;
        return (int)(hash & 0x7FFFFFFF);
    }

    internal static string FullName(INamedTypeSymbol type)
    {
        var parts = new List<string>();
        for (ISymbol? symbol = type; symbol is INamedTypeSymbol named; symbol = named.ContainingType) parts.Insert(0, named.MetadataName);
        var space = type.ContainingNamespace;
        return space == null || space.IsGlobalNamespace ? string.Join(".", parts) : space.ToDisplayString() + "." + string.Join(".", parts);
    }

    internal static IEnumerable<IFieldSymbol> Fields(INamedTypeSymbol type) =>
        type.GetMembers().OfType<IFieldSymbol>().Where(field => !field.IsStatic && !field.IsConst);

    internal static AttributeData? AttributeOf(ISymbol symbol, string name) =>
        symbol.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString() == name);

    /// <summary>A field's name in code: an auto-property's, also a record struct's, for its hidden field.</summary>
    internal static string NameOf(IFieldSymbol field)
    {
        if (field.AssociatedSymbol is { } property) return property.Name;
        const string Hidden = ">k__BackingField";
        return field.Name.StartsWith("<") && field.Name.EndsWith(Hidden) ? field.Name.Substring(1, field.Name.Length - 1 - Hidden.Length) : field.Name;
    }

    internal static IReadOnlyList<string>? SavedAs(IFieldSymbol field)
    {
        var attribute = AttributeOf(field, SavedAsName) ?? (field.AssociatedSymbol is { } property ? AttributeOf(property, SavedAsName) : null);
        if (attribute == null) return null;
        var names = attribute.ConstructorArguments.SelectMany(argument => argument.Kind == TypedConstantKind.Array ? argument.Values : ImmutableArray.Create(argument))
                             .Select(value => value.Value as string).Where(value => value != null).Select(value => value!).ToList();
        return names.Count == 0 ? null : names;
    }

    /// <summary>What a scene keys a field by: its [SavedAs] names, or its own.</summary>
    private static IReadOnlyList<string> KeysOf(IFieldSymbol field, bool snakeCase) => SavedAs(field) ?? [snakeCase ? SnakeCase(NameOf(field)) : NameOf(field)];

    /// <summary>An expression that is a <c>ref</c> to <paramref name="field"/> of <paramref name="owner"/>: the field
    /// itself when code can write it, else an accessor the generated class declares.</summary>
    private static string Access(Writing writing, IFieldSymbol field, string owner, bool readOnlyOwner)
    {
        var direct = field.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal && !field.IsReadOnly && field.AssociatedSymbol == null;
        if (direct) return owner + "." + field.Name;
        var accessor = $"Field{writing.Number}_{writing.Locals++}";
        writing.Extra.Append("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = ")
               .Append(Literal(field.Name)).Append(")] private static extern ref ").Append(TypeOf(field.Type)).Append(' ').Append(accessor)
               .Append("(ref ").Append(TypeOf(field.ContainingType)).AppendLine(" owner);");
        return $"{accessor}(ref {(readOnlyOwner ? $"{Unsafe}.AsRef(in {owner})" : owner)})";
    }

    internal static string TypeOf(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    /// <summary>Whether a scene holds a value of <paramref name="type"/> by a name its plugin gives it.</summary>
    internal static bool IsSceneNamed(ITypeSymbol type) =>
        type.IsValueType && type.AllInterfaces.Any(contract => contract.OriginalDefinition.ToDisplayString() == SceneNamedName);

    /// <summary>Whether a scene holds a value of <paramref name="type"/> as one name: an entity, an asset, a resource, or what a plugin names.</summary>
    private static bool IsSavedByName(ITypeSymbol type) =>
        type.ToDisplayString() is EntityName or AssetIdName || type.OriginalDefinition.ToDisplayString() == HandleName || IsSceneNamed(type);

    private static void WriteFields(Writing writing, INamedTypeSymbol type, string value, string defaults, bool snakeCase, bool compare, int depth)
    {
        if (depth > MostDepth)
        {
            writing.Problem ??= "it nests too deeply";
            return;
        }
        var keys = Fields(type).SelectMany(field => KeysOf(field, snakeCase)).ToList();
        foreach (var field in Fields(type))
        {
            if (writing.Problem != null) return;
            if (field.IsFixedSizeBuffer)
            {
                writing.Problem = $"its field {field.Name} is a fixed buffer; an [InlineArray] struct is what a scene holds";
                return;
            }
            var fieldName = NameOf(field);
            var savedAs = SavedAs(field);
            var readTarget = Access(writing, field, value, readOnlyOwner: false);
            var writeSource = Access(writing, field, value, readOnlyOwner: true);
            var writeDefault = compare ? Access(writing, field, defaults, readOnlyOwner: true) : null;
            if (savedAs is { Count: > 1 })
            {
                if (field.Type is not INamedTypeSymbol parts || Fields(parts).Count() != savedAs.Count)
                {
                    writing.Problem = $"[SavedAs] with {savedAs.Count} names on {fieldName} needs a struct of as many fields";
                    return;
                }
                var at = 0;
                foreach (var part in Fields(parts))
                {
                    var key = savedAs[at++];
                    WriteValue(writing, part.Type, key, $"json.ValueTextEquals({Literal(key)}u8)", Access(writing, part, readTarget, false), Access(writing, part, writeSource, true),
                               writeDefault == null ? null : Access(writing, part, writeDefault, true), snakeCase, depth + 1);
                }
                continue;
            }
            var saved = KeysOf(field, snakeCase)[0];
            var isAt = FormerNames.IsAt(saved, field.AssociatedSymbol ?? field, snakeCase, keys);
            WriteValue(writing, field.Type, saved, isAt, readTarget, writeSource, writeDefault, snakeCase, depth + 1);
        }
    }

    internal static string? Scalar(ITypeSymbol type) => type.SpecialType switch
    {
        SpecialType.System_Boolean => "Boolean",
        SpecialType.System_Byte => "Byte",
        SpecialType.System_SByte => "SByte",
        SpecialType.System_Int16 => "Int16",
        SpecialType.System_UInt16 => "UInt16",
        SpecialType.System_Int32 => "Int32",
        SpecialType.System_UInt32 => "UInt32",
        SpecialType.System_Int64 => "Int64",
        SpecialType.System_UInt64 => "UInt64",
        SpecialType.System_Single => "Single",
        SpecialType.System_Double => "Double",
        _ => null,
    };

    /// <summary>One value: read from the scene into <paramref name="target"/>, written from <paramref name="source"/>
    /// unless it is <paramref name="defaults"/>'s, or always when there are none to hold it against. <paramref name="isAt"/> is
    /// the condition that the reader is at its key.</summary>
    private static void WriteValue(Writing writing, ITypeSymbol type, string key, string isAt, string target, string source, string? defaults, bool snakeCase, int depth)
    {
        var keyText = Literal(key);
        var read = writing.Read;
        var write = writing.Write;
        read.Append("        if (").Append(isAt).Append(") { json.Read(); ");
        string? differs = null;
        if (Scalar(type) is { } scalar)
        {
            read.Append(target).Append(" = reader.").Append(scalar).Append("(ref json, ").Append(keyText).AppendLine("); return true; }");
            if (defaults != null) differs = $"{source} != {defaults}";
            var call = scalar is "Single" or "Double" ? "Number" : scalar == "Boolean" ? "Json.WriteBoolean" : "Json.WriteNumber";
            Guarded(write, differs, $"writer.{call}({keyText}, {source});");
            return;
        }
        if (IsSavedByName(type))
        {
            var (reading, writer) = type.ToDisplayString() == EntityName ? ("Entity", "Entity")
                : type.ToDisplayString() == AssetIdName ? ("Asset", "Asset")
                : IsSceneNamed(type) ? ($"Named<{TypeOf(type)}>", "Named")
                : ($"Resource<{TypeOf(((INamedTypeSymbol)type).TypeArguments[0])}>", "Resource");
            read.Append(target).Append(" = reader.").Append(reading).Append("(ref json, ").Append(keyText).AppendLine("); return true; }");
            if (defaults != null) differs = $"!{source}.Equals({defaults})";
            Guarded(write, differs, $"writer.{writer}({keyText}, {source});");
            return;
        }
        if (type is not INamedTypeSymbol named || !type.IsValueType)
        {
            writing.Problem = $"{key} is a {type.ToDisplayString()}, which is no plain value";
            return;
        }
        if (named.TypeKind == TypeKind.Enum)
        {
            var names = $"Members{writing.Number}_{writing.Locals++}";
            var others = FormerNames.DeclareMembers(writing.Extra, names, named);
            read.Append(target).Append(" = (").Append(TypeOf(type)).Append(")reader.Member(ref json, ").Append(keyText).Append(", ").Append(names).Append(others).AppendLine("); return true; }");
            if (defaults != null) differs = $"{source} != {defaults}";
            Guarded(write, differs, $"writer.Member({keyText}, (long){source}, {names});");
            return;
        }
        if (AttributeOf(named, InlineArrayName) is { } inline)
        {
            var length = (int)inline.ConstructorArguments[0].Value!;
            var element = Fields(named).First().Type;
            var span = $"global::System.Runtime.InteropServices.MemoryMarshal.CreateSpan(ref {Unsafe}.As<{TypeOf(type)}, {TypeOf(element)}>(ref {target}), {length})";
            var readSpan = $"global::System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpan(ref {Unsafe}.As<{TypeOf(type)}, {TypeOf(element)}>(ref {Unsafe}.AsRef(in {source})), {length})";
            if (defaults != null) differs = $"!{Scenes}SceneValues.Same(in {source}, in {defaults})";
            if (element.SpecialType == SpecialType.System_Byte)
            {
                read.Append("reader.Text(ref json, ").Append(keyText).Append(", ").Append(span).AppendLine("); return true; }");
                Guarded(write, differs, $"writer.Text({keyText}, {readSpan});");
                return;
            }
            var items = "items" + writing.Locals++;
            var index = "index" + writing.Locals++;
            if (ItemOf(writing, element, keyText, $"{items}[{index}]", "all[at]", snakeCase, depth) is not var (readItem, writeItem))
            {
                writing.Problem ??= $"{key} is a list of {element.ToDisplayString()}, which a scene does not hold";
                return;
            }
            read.AppendLine()
                .Append("            var ").Append(items).Append(" = ").Append(span).AppendLine(";")
                .Append("            var ").Append(index).AppendLine(" = 0;")
                .Append("            reader.ExpectList(ref json, ").Append(keyText).AppendLine(");")
                .Append("            while (").Append(Scenes).Append("SceneReader.NextItem(ref json)) if (").Append(index).Append(" < ").Append(items).Append(".Length) { ")
                .Append(readItem).Append(' ').Append(index).AppendLine("++; } else json.Skip();")
                .AppendLine("            return true;")
                .AppendLine("        }");
            var last = defaults == null ? $"{length}"
                : $"{Scenes}SceneValues.End({readSpan}, global::System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpan(ref {Unsafe}.As<{TypeOf(type)}, {TypeOf(element)}>(ref {Unsafe}.AsRef(in {defaults})), {length}))";
            Guarded(write, differs, $"{{ var all = {readSpan}; writer.Json.WriteStartArray({keyText}); for (var at = 0; at < {last}; at++) {writeItem} writer.Json.WriteEndArray(); }}");
            return;
        }
        if (named.SpecialType != SpecialType.None)
        {
            writing.Problem = $"{key} is a {type.ToDisplayString()}, which a scene does not hold";
            return;
        }
        // A nested struct is written whole when any of it is not its default's.
        var method = DeclareNested(writing, named, snakeCase, depth);
        read.Append("reader.Fields<").Append(TypeOf(type)).Append(">(ref json, ").Append(keyText).Append(", ref ").Append(target).Append(", Read").Append(method).AppendLine("); return true; }");
        if (defaults != null) differs = $"!{Scenes}SceneValues.Same(in {source}, in {defaults})";
        Guarded(write, differs, $"{{ writer.Json.WriteStartObject({keyText}); Write{method}(writer, in {source}); writer.Json.WriteEndObject(); }}");
    }

    /// <summary>How one item of a list is read into <paramref name="target"/> and written from <paramref name="source"/>; null for what a scene does not
    /// hold. A struct is read over a new one, so that what the scene leaves out is as the struct's own constructor has it.</summary>
    private static (string Read, string Write)? ItemOf(Writing writing, ITypeSymbol element, string keyText, string target, string source, bool snakeCase, int depth)
    {
        var name = TypeOf(element);
        if (Scalar(element) is { } scalar)
        {
            var call = scalar is "Single" or "Double" ? "Number" : scalar == "Boolean" ? "Json.WriteBooleanValue" : "Json.WriteNumberValue";
            return ($"{target} = reader.{scalar}(ref json, {keyText});", $"writer.{call}({source});");
        }
        if (IsSceneNamed(element)) return ($"{target} = reader.Named<{name}>(ref json, {keyText});", $"writer.NamedValue({source});");
        if (element.ToDisplayString() == EntityName) return ($"{target} = reader.Entity(ref json, {keyText});", $"writer.EntityValue({source});");
        if (element.ToDisplayString() == AssetIdName) return ($"{target} = reader.Asset(ref json, {keyText});", $"writer.AssetValue({source});");
        if (element is not INamedTypeSymbol { IsValueType: true } named) return null;
        if (element.OriginalDefinition.ToDisplayString() == HandleName)
            return ($"{target} = reader.Resource<{TypeOf(named.TypeArguments[0])}>(ref json, {keyText});", $"writer.ResourceValue({source});");
        if (named.TypeKind == TypeKind.Enum)
        {
            var names = $"Members{writing.Number}_{writing.Locals++}";
            var others = FormerNames.DeclareMembers(writing.Extra, names, named);
            return ($"{target} = ({name})reader.Member(ref json, {keyText}, {names}{others});", $"writer.MemberValue((long){source}, {names});");
        }
        if (named.SpecialType != SpecialType.None || AttributeOf(named, InlineArrayName) != null) return null;
        var method = DeclareNested(writing, named, snakeCase, depth);
        return ($"{target} = new {name}(); reader.Fields<{name}>(ref json, {keyText}, ref {target}, Read{method});",
                $"{{ writer.Json.WriteStartObject(); Write{method}(writer, in {source}); writer.Json.WriteEndObject(); }}");
    }

    /// <summary>The methods that read a nested struct field by field and write it whole; what their names have in common.</summary>
    private static string DeclareNested(Writing writing, INamedTypeSymbol type, bool snakeCase, int depth)
    {
        var method = $"Nested{writing.Number}_{writing.Locals++}";
        var nested = new Writing(writing.Number) { Locals = writing.Locals };
        WriteFields(nested, type, "value", "", snakeCase, compare: false, depth);
        writing.Locals = nested.Locals;
        writing.Problem ??= nested.Problem;
        writing.Extra.Append(nested.Extra)
               .Append("    private static bool Read").Append(method).Append('(').Append(Scenes).Append("SceneReader reader, ref global::System.Text.Json.Utf8JsonReader json, ref ")
               .Append(TypeOf(type)).AppendLine(" value)").AppendLine("    {").Append(nested.Read).AppendLine("        return false;").AppendLine("    }")
               .Append("    private static void Write").Append(method).Append('(').Append(Scenes).Append("SceneWriter writer, in ").Append(TypeOf(type))
               .AppendLine(" value)").AppendLine("    {").Append(nested.Write).AppendLine("    }");
        return method;
    }

    private static void Guarded(StringBuilder write, string? differs, string statement)
    {
        write.Append("        ");
        if (differs != null) write.Append("if (").Append(differs).Append(") ");
        write.AppendLine(statement);
    }

    /// <summary><c>AngularVelocity</c> as <c>angular_velocity</c>, as Fluxion.Ecs names saved fields.</summary>
    internal static string SnakeCase(string name)
    {
        var text = new StringBuilder(name.Length + 4);
        for (var index = 0; index < name.Length; index++)
        {
            var letter = name[index];
            if (char.IsUpper(letter))
            {
                var afterLower = index > 0 && (char.IsLower(name[index - 1]) || char.IsDigit(name[index - 1]));
                var endsAcronym = index > 0 && char.IsUpper(name[index - 1]) && index + 1 < name.Length && char.IsLower(name[index + 1]);
                if (afterLower || endsAcronym) text.Append('_');
                text.Append(char.ToLowerInvariant(letter));
            }
            else text.Append(letter);
        }
        return text.ToString();
    }

    internal static string Literal(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static void Emit(SourceProductionContext output, ImmutableArray<Described?> all)
    {
        var components = all.Where(component => component != null).Select(component => component!).GroupBy(component => component.TypeName).Select(group => group.First()).ToList();
        if (components.Count == 0) return;
        FormerNames.Check(output, components.Select(component => (component.TypeName, component.Former, component.Where)));
        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/> by Fluxion.Core.Generators: how a scene holds each component.");
        source.AppendLine("#pragma warning disable CS8618, CS0649");
        source.AppendLine("namespace Fluxion.Core.Generated;");
        source.AppendLine("file static class SceneRegistration");
        source.AppendLine("{");
        source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        source.AppendLine("    internal static void Register()");
        source.AppendLine("    {");
        var number = 0;
        foreach (var component in components)
        {
            if (component.Problem != null)
            {
                output.ReportDiagnostic(Diagnostic.Create(LeftOut, component.Where, component.TypeName, component.Problem));
                continue;
            }
            source.Append("        ").Append(Scenes).Append("SceneComponents.Add<").Append(component.TypeName).Append(">(").Append(Literal(component.Name))
                  .Append(", new ").Append(component.TypeName).Append("(), Read").Append(number).Append(", Write").Append(number).Append(", ").Append(component.Hints).Append(component.Fields).AppendLine(");");
            number++;
        }
        source.AppendLine("    }");
        number = 0;
        foreach (var component in components)
        {
            if (component.Problem != null) continue;
            source.Append(component.Extra);
            source.Append("    private static bool Read").Append(number).Append('(').Append(Scenes).Append("SceneReader reader, ref global::System.Text.Json.Utf8JsonReader json, ref ")
                  .Append(component.TypeName).AppendLine(" value)").AppendLine("    {").Append(component.Read).AppendLine("        return false;").AppendLine("    }");
            source.Append("    private static void Write").Append(number).Append('(').Append(Scenes).Append("SceneWriter writer, in ").Append(component.TypeName)
                  .Append(" value, in ").Append(component.TypeName).AppendLine(" defaults)").AppendLine("    {").Append(component.Write).AppendLine("    }");
            number++;
        }
        source.AppendLine("}");
        output.AddSource("SceneRegistration.g.cs", source.ToString());
    }
}
