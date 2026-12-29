// SPDX-License-Identifier: MIT OR Apache-2.0
// Every class made from Fluxion.Core.Scripting.Script gets its table written
// at compile time and handed to the engine by a module initializer: the hooks
// it overrides, what connects the messages it hears by IHears<T>, its fields
// read and written typed, and how a scene makes it and holds them. The world
// calls only those hooks, and nothing is asked by reflection when the program
// runs. A public field, or a public auto-property with a public setter, is
// held by scenes; one of a type no scene holds is left out with a warning,
// and [NonSerialized] leaves one out without it.
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Fluxion.Core.Generators.SceneGenerator;

namespace Fluxion.Core.Generators;

[Generator(LanguageNames.CSharp)]
public sealed class ScriptGenerator : IIncrementalGenerator
{
    private const string ScriptName = "Fluxion.Core.Scripting.Script";
    private const string Scripting = "global::Fluxion.Core.Scripting.";
    private const string Scenes = "global::Fluxion.Core.Scenes.";
    private const string Json = "global::System.Text.Json.";
    private const string HearsName = "Fluxion.Core.Scripting.IHears<TMessage>";
    private const string NonSerializedName = "System.NonSerializedAttribute";
    private const string SavedMembersName = "Fluxion.Core.Scripting.SavedMembersAttribute";
    private const string EntityName = "Fluxion.Core.World.Entity";
    private const string EntityIdName = "Fluxion.Ecs.EntityId";
    private const string ComponentName = "Fluxion.Core.World.Component<T>";
    private const string AssetIdName = "Fluxion.Core.Assets.AssetId";
    private const string HandleName = "Fluxion.Core.Resources.Handle<T>";
    private const string ListName = "System.Collections.Generic.List<T>";
    private const string NumericsName = "System.Numerics.";
    private const string UnsafeName = "global::System.Runtime.CompilerServices.Unsafe";
    private const string LeftOutKind = "left out", NotHeardKind = "not heard", NotMadeKind = "not made";
    private const int MostDepth = 8;

    /// <summary>The vectors a scene holds as the lists of their numbers.</summary>
    private static readonly string[] Vectors = ["Vector2", "Vector3", "Vector4", "Quaternion"];

    /// <summary>What a script's object in a scene keys beside its fields.</summary>
    private static readonly string[] Reserved = ["type", "enabled", "pause"];

    /// <summary>Each hook's method and its bit in ScriptHooks.</summary>
    private static readonly (string Method, int Bit)[] Hooks =
        [("OnStart", 1 << 0), ("OnFixedUpdate", 1 << 1), ("OnUpdate", 1 << 2), ("OnStop", 1 << 3), ("OnInput", 1 << 4),
         ("OnUnhandledInput", 1 << 5)];

    private static readonly DiagnosticDescriptor LeftOut = new(
        "FXCORE004", "A script field no scene can hold", "{0}.{1} is left out of scenes: {2}; [NonSerialized] leaves it out without this warning",
        "Fluxion.Core", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor NotHeard = new(
        "FXCORE005", "A message a generic script hears by its type parameter", "{0} hears {1}, which its type arguments decide, and nothing connects it",
        "Fluxion.Core", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor NotMade = new(
        "FXCORE007", "A script no scene can make",
        "{0} is put on by code only and never saved in a scene, as each of its constructors takes arguments; a constructor with none, private if need be, lets a scene make it",
        "Fluxion.Core", DiagnosticSeverity.Info, isEnabledByDefault: true);

    /// <summary>A script another project may derive from or close, and what it saves of its own: name, key, ...</summary>
    private sealed record SavedInfo(string Script, string Members);

    /// <summary>A script type and its table's code: the code that makes one for a scene (null when none can), its field
    /// table, its scene reader and writer and their helpers, and what is wrong, a line a problem of a kind, a member and
    /// why, tab-separated.</summary>
    private sealed record ScriptInfo(string TypeName, string Name, int Hooks, string Hears, bool Generic, string? Make,
        string Hints, string Fields, string Read, string Write, string Extra, string Former, string Answers, string Problems, Location? Where)
    {
        public bool CanCreate => Make != null;
    }

    /// <summary>What one script's code is written into, and the helpers it has written already, by type.</summary>
    private sealed class Code(int number)
    {
        public readonly StringBuilder Fields = new();
        public readonly StringBuilder Read = new();
        public readonly StringBuilder Write = new();
        public readonly StringBuilder Extra = new();
        public readonly StringBuilder Problems = new();
        public readonly Dictionary<string, string> Helpers = [];
        public readonly int Number = number;
        public int Locals;
        public string? Problem;

        public string Next(string what) => $"{what}{Number}_{Locals++}";
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var scripts = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is ClassDeclarationSyntax { BaseList: not null },
            static (declared, token) => Describe(declared, token));
        // Each closed type of a generic script of the project's that its code names gets a table of its own, so that a
        // scene holds it under that name.
        var closed = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is GenericNameSyntax,
            static (named, token) => DescribeClosed(named, token));
        context.RegisterSourceOutput(scripts.Where(static script => script != null).Collect().Combine(closed.Where(static script => script != null).Collect()),
            static (context, both) => Emit(context, both.Left.AddRange(both.Right)));
        // What each script another project may derive from or close saves of its own, for that project's generator.
        var saved = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is ClassDeclarationSyntax { BaseList: not null },
            static (declared, token) => DescribeSaved(declared, token));
        context.RegisterSourceOutput(saved.Where(static members => members != null).Collect(), static (context, all) => EmitSaved(context, all));
    }

    private static ScriptInfo? Describe(GeneratorSyntaxContext declared, CancellationToken token) =>
        declared.SemanticModel.GetDeclaredSymbol(declared.Node, token) is INamedTypeSymbol type ? DescribeType(type, declared.SemanticModel.Compilation) : null;

    /// <summary>A generic script, the project's or another's, closed with types its code can name:
    /// <c>Holder&lt;Coin&gt;</c>.</summary>
    private static ScriptInfo? DescribeClosed(GeneratorSyntaxContext named, CancellationToken token)
    {
        if (named.SemanticModel.GetSymbolInfo(named.Node, token).Symbol is not INamedTypeSymbol { IsGenericType: true, IsUnboundGenericType: false } type
            || type.TypeArguments.Any(Open) || !type.TypeArguments.All(Nameable))
            return null;
        return DescribeType(type, named.SemanticModel.Compilation);
    }

    /// <summary>A script another project may derive from or close, one not sealed or a generic one, with what it saves
    /// of its own.</summary>
    private static SavedInfo? DescribeSaved(GeneratorSyntaxContext declared, CancellationToken token)
    {
        if (declared.SemanticModel.GetDeclaredSymbol(declared.Node, token) is not INamedTypeSymbol type || !Visible(type)
            || type.IsSealed && !type.IsGenericType || !IsScript(type))
            return null;
        var members = new StringBuilder();
        foreach (var (member, key, _) in OwnSaved(type))
            if (key != null) members.Append(", ").Append(Literal(member.Name)).Append(", ").Append(Literal(key));
        return new(TypeOf(type.IsGenericType ? type.ConstructUnboundGenericType() : type), members.ToString());
    }

    private static bool IsScript(INamedTypeSymbol type)
    {
        for (var level = type.BaseType; level != null; level = level.BaseType)
            if (level.ToDisplayString() == ScriptName) return true;
        return false;
    }

    /// <summary>Whether generated code can name a type: none of it private or protected.</summary>
    private static bool Nameable(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => Nameable(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.All(Nameable) && Visible(named),
        _ => true,
    };

    private static bool Visible(INamedTypeSymbol type)
    {
        for (var outer = type; outer != null; outer = outer.ContainingType)
            if (outer.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal)
                return false;
        return true;
    }

    private static ScriptInfo? DescribeType(INamedTypeSymbol type, Compilation compilation)
    {
        if (type.IsAbstract) return null;
        // A type the registration cannot name is left to the engine, which then calls every hook.
        if (!Visible(type)) return null;
        var hooks = 0;
        var isScript = false;
        for (var level = type; level != null; level = level.BaseType)
        {
            if (level.ToDisplayString() == ScriptName)
            {
                isScript = true;
                break;
            }
            foreach (var member in level.GetMembers())
            {
                if (member is not IMethodSymbol { IsOverride: true } method) continue;
                foreach (var (name, bit) in Hooks)
                    if (method.Name == name) hooks |= bit;
            }
        }
        if (!isScript) return null;

        var code = new Code(StableNumber(TypeOf(type)));
        var hears = new List<string>();
        foreach (var contract in type.AllInterfaces)
        {
            if (contract.OriginalDefinition.ToDisplayString() != HearsName) continue;
            var message = contract.TypeArguments[0];
            if (Open(message)) code.Problems.Append(NotHeardKind).Append('\t').Append(message.ToDisplayString()).AppendLine("\t");
            else hears.Add(TypeOf(message));
        }
        var where = type.Locations.FirstOrDefault();
        if (type.IsGenericType && type.TypeArguments.Any(Open))
            return new(TypeOf(type.ConstructUnboundGenericType()), FullName(type), hooks, string.Join(",", hears), Generic: true, Make: null,
                       "", "", "", "", "", "", "", code.Problems.ToString(), where);

        var typeName = TypeOf(type);
        var make = Maker(code, type, typeName, compilation);
        if (make == null) code.Problems.Append(NotMadeKind).AppendLine("\t\t");
        var seen = new HashSet<string>();
        var keys = new List<string>();
        for (var level = type; level != null && level.ToDisplayString() != ScriptName; level = level.BaseType)
            keys.AddRange(OwnSaved(level).Select(saved => saved.Key).OfType<string>());
        for (var level = type; level != null && level.ToDisplayString() != ScriptName; level = level.BaseType)
            foreach (var (member, key, valueType) in OwnSaved(level))
            {
                if (!seen.Add(member.Name) || key == null) continue;
                if (Reserved.Contains(key))
                {
                    LeaveOut(code, member.Name, $"\"{key}\" is what a scene keys a script's own {key} by; [SavedAs] gives it another name");
                    continue;
                }
                AddMember(code, typeName, member, key, valueType, keys);
            }
        // A closed generic one is named as its code names it: Game.Holder<Game.Coin>.
        return new(typeName, type.IsGenericType ? type.ToDisplayString() : FullName(type), hooks, string.Join(",", hears), Generic: false, make,
                   ApiGenerator.HintsOf(type, withNode: true) ?? "", code.Fields.ToString(), code.Read.ToString(), code.Write.ToString(), code.Extra.ToString(),
                   type.IsGenericType ? "" : FormerNames.Joined(type), ConnectionGenerator.AnswersOf(type, typeName), code.Problems.ToString(), where);
    }

    /// <summary>What <paramref name="level"/> declares that a scene saves, each with its key: its public fields and the
    /// backing fields of its public auto-properties; a <c>[NonSerialized]</c> one has no key, and hides one of its name
    /// further down. Another project's type is read from its assembly's <c>[SavedMembers]</c>, since what is private
    /// or <c>[NonSerialized]</c> does not show through an assembly.</summary>
    private static IEnumerable<(ISymbol Member, string? Key, ITypeSymbol Type)> OwnSaved(INamedTypeSymbol level)
    {
        if (!level.OriginalDefinition.Locations.Any(location => location.IsInSource) && SavedMembersOf(level) is { } listed)
        {
            for (var at = 0; at + 1 < listed.Length; at += 2)
                switch (level.GetMembers(listed[at]).FirstOrDefault())
                {
                    case IFieldSymbol field: yield return (field, listed[at + 1], field.Type); break;
                    case IPropertySymbol property: yield return (property, listed[at + 1], property.Type); break;
                }
            yield break;
        }
        foreach (var member in level.GetMembers())
        {
            if (member.IsStatic || member.DeclaredAccessibility != Accessibility.Public || member.IsImplicitlyDeclared) continue;
            ITypeSymbol valueType;
            IFieldSymbol stored;
            switch (member)
            {
                case IFieldSymbol { IsConst: false, IsReadOnly: false, AssociatedSymbol: null } field:
                    valueType = field.Type;
                    stored = field;
                    break;
                case IPropertySymbol { IsIndexer: false, GetMethod.DeclaredAccessibility: Accessibility.Public,
                                       SetMethod: { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false } } property
                    when BackingField(level, property) is { } backing:
                    valueType = property.Type;
                    stored = backing;
                    break;
                default:
                    continue;
            }
            var savedAs = SavedAs(stored);
            yield return (member, AttributeOf(stored, NonSerializedName) != null ? null : savedAs is { Count: 1 } ? savedAs[0] : member.Name, valueType);
        }
    }

    /// <summary>Each saved member's name and key that <paramref name="level"/>'s assembly lists for it, or null.</summary>
    private static string[]? SavedMembersOf(INamedTypeSymbol level)
    {
        foreach (var attribute in level.ContainingAssembly.GetAttributes())
            if (attribute.AttributeClass?.ToDisplayString() == SavedMembersName && attribute.ConstructorArguments.Length == 2
                && attribute.ConstructorArguments[0].Value is INamedTypeSymbol script
                && SymbolEqualityComparer.Default.Equals(script.OriginalDefinition, level.OriginalDefinition))
                return [.. attribute.ConstructorArguments[1].Values.Select(value => (string)value.Value!)];
        return null;
    }

    /// <summary>The code that makes one for a scene: a constructor that needs no arguments given and that this project
    /// may call, called, or one that takes none however private, through an accessor. Null when each constructor takes
    /// arguments.</summary>
    private static string? Maker(Code code, INamedTypeSymbol type, string typeName, Compilation compilation)
    {
        if (type.InstanceConstructors.Any(constructor => constructor.Parameters.All(parameter => parameter.IsOptional || parameter.IsParams)
                && compilation.IsSymbolAccessibleWithin(constructor, compilation.Assembly)))
            return $"new {typeName}()";
        if (!type.InstanceConstructors.Any(constructor => constructor.Parameters.Length == 0)) return null;
        var accessor = code.Next("Make");
        code.Extra.Append("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Constructor)] private static extern ")
            .Append(typeName).Append(' ').Append(accessor).AppendLine("();");
        return accessor + "()";
    }

    private static IFieldSymbol? BackingField(INamedTypeSymbol level, IPropertySymbol property) =>
        level.GetMembers().OfType<IFieldSymbol>().FirstOrDefault(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property));

    /// <summary>Whether a type is decided by a type parameter.</summary>
    private static bool Open(ITypeSymbol type) => type switch
    {
        ITypeParameterSymbol => true,
        IArrayTypeSymbol array => Open(array.ElementType),
        INamedTypeSymbol named => named.TypeArguments.Any(Open),
        _ => false,
    };

    private static void LeaveOut(Code code, string member, string why) =>
        code.Problems.Append(LeftOutKind).Append('\t').Append(member).Append('\t').AppendLine(why);

    /// <summary>One field of the script: read from a scene, written when it differs from a new one's, and listed typed.</summary>
    private static void AddMember(Code code, string typeName, ISymbol symbol, string key, ITypeSymbol type, ICollection<string> keys)
    {
        var member = symbol.Name;
        code.Problem = null;
        var keyText = Literal(key);
        var read = ReadOf(code, type, keyText, "script." + member, depth: 0);
        var write = WriteOf(code, type, "script." + member, depth: 0);
        if (read == null || write == null)
        {
            LeaveOut(code, member, code.Problem ?? "no scene holds it");
            return;
        }
        var valueType = TypeOf(type);
        code.Read.Append("        if (").Append(FormerNames.IsAt(key, symbol, snakeCase: false, keys)).Append(") { json.Read(); script.")
            .Append(member).Append(" = ").Append(read).AppendLine("; return true; }");
        code.Write.Append("        if (defaults is null || ").Append(Differs(type, "script." + member, "defaults." + member)).Append(") { writer.Json.WritePropertyName(")
            .Append(keyText).Append("u8); ").Append(write).AppendLine(" }");
        code.Fields.Append("                new ").Append(Scripting).Append("ScriptField<").Append(typeName).Append(", ").Append(valueType).Append(">(")
            .Append(keyText).Append(", ").Append(Literal(member)).Append(", static script => script.").Append(member)
            .Append(", static (script, value) => script.").Append(member).Append(" = value)")
            .Append(ApiGenerator.HintsOf(symbol, withNode: true) is { } hints ? $" {{ Hints = {hints} }}" : "").AppendLine(",");
    }

    private static string? Vector(ITypeSymbol type)
    {
        var name = type.ToDisplayString();
        if (!name.StartsWith(NumericsName)) return null;
        name = name.Substring(NumericsName.Length);
        return Vectors.Contains(name) ? name : null;
    }

    /// <summary>An array or a <c>List</c>'s item type, or null for neither.</summary>
    private static ITypeSymbol? ItemOf(ITypeSymbol type, out bool isArray)
    {
        isArray = type is IArrayTypeSymbol { Rank: 1 };
        if (isArray) return ((IArrayTypeSymbol)type).ElementType;
        return type is INamedTypeSymbol named && named.OriginalDefinition.ToDisplayString() == ListName ? named.TypeArguments[0] : null;
    }

    private static bool IsStruct(ITypeSymbol type) =>
        type is INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } named
        && named.OriginalDefinition.SpecialType != SpecialType.System_Nullable_T;

    /// <summary>The names a scene gives an enum's members, in a field of the registration's.</summary>
    private static string MemberNames(Code code, INamedTypeSymbol type)
    {
        var typeName = TypeOf(type);
        if (code.Helpers.TryGetValue("names " + typeName, out var known)) return known;
        var names = code.Next("Members");
        code.Helpers["others " + typeName] = FormerNames.DeclareMembers(code.Extra, names, type);
        return code.Helpers["names " + typeName] = names;
    }

    /// <summary>An expression that reads a <paramref name="type"/> from the token the reader <c>json</c> is at; for a
    /// struct, over <paramref name="current"/>. Null, with why in the code's problem, for a type no scene holds.</summary>
    private static string? ReadOf(Code code, ITypeSymbol type, string key, string current, int depth)
    {
        if (depth > MostDepth)
        {
            code.Problem = "it nests too deeply";
            return null;
        }
        if (Scalar(type) is { } scalar) return $"reader.{scalar}(ref json, {key})";
        if (type.SpecialType == SpecialType.System_String) return $"reader.TextOrNull(ref json, {key})";
        var display = type.ToDisplayString();
        if (display == EntityName) return $"reader.WorldEntity(ref json, {key})";
        if (display == EntityIdName) return $"reader.Entity(ref json, {key})";
        if (type.OriginalDefinition.ToDisplayString() == ComponentName)
            return $"reader.Part<{TypeOf(((INamedTypeSymbol)type).TypeArguments[0])}>(ref json, {key})";
        if (display == AssetIdName) return $"reader.Asset(ref json, {key})";
        if (type.OriginalDefinition.ToDisplayString() == HandleName)
            return $"reader.Resource<{TypeOf(((INamedTypeSymbol)type).TypeArguments[0])}>(ref json, {key})";
        if (IsSceneNamed(type)) return $"reader.Named<{TypeOf(type)}>(ref json, {key})";
        if (Vector(type) is { } vector) return $"reader.{vector}(ref json, {key})";
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumType)
            return $"({TypeOf(type)})reader.Member(ref json, {key}, {MemberNames(code, enumType)}{code.Helpers["others " + TypeOf(type)]})";
        if (ItemOf(type, out var isArray) is { } item) return ReadList(code, type, item, isArray, depth) is { } list ? $"{list}(reader, ref json, {key})" : null;
        if (IsStruct(type))
            return ReadStruct(code, (INamedTypeSymbol)type, depth) is { } nested ? $"reader.Fields<{TypeOf(type)}>(ref json, {key}, {current}, {nested})" : null;
        code.Problem = $"a {type.ToDisplayString()} is no value a scene holds";
        return null;
    }

    /// <summary>A statement that writes a <paramref name="type"/> from <paramref name="source"/>, with no key.</summary>
    private static string? WriteOf(Code code, ITypeSymbol type, string source, int depth)
    {
        if (depth > MostDepth)
        {
            code.Problem = "it nests too deeply";
            return null;
        }
        if (Scalar(type) is { } scalar) return $"writer.{(scalar is "Single" or "Double" ? "Number" : scalar == "Boolean" ? "Json.WriteBooleanValue" : "Json.WriteNumberValue")}({source});";
        if (type.SpecialType == SpecialType.System_String) return $"writer.TextValue({source});";
        var display = type.ToDisplayString();
        if (display == EntityName || display == EntityIdName) return $"writer.EntityValue({source});";
        if (type.OriginalDefinition.ToDisplayString() == ComponentName) return $"writer.EntityValue({source}.Entity);";
        if (display == AssetIdName) return $"writer.AssetValue({source});";
        if (type.OriginalDefinition.ToDisplayString() == HandleName) return $"writer.ResourceValue({source});";
        if (IsSceneNamed(type)) return $"writer.NamedValue({source});";
        if (Vector(type) != null) return $"writer.VectorValue({source});";
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumType) return $"writer.MemberValue((long){source}, {MemberNames(code, enumType)});";
        if (ItemOf(type, out _) is { } item) return WriteList(code, type, item, depth) is { } list ? $"{list}(writer, {source});" : null;
        if (IsStruct(type)) return WriteStruct(code, (INamedTypeSymbol)type, depth) is { } nested ? $"{nested}(writer, {source});" : null;
        code.Problem = $"a {type.ToDisplayString()} is no value a scene holds";
        return null;
    }

    /// <summary>Whether a field's value is not a new script's: a list by its items, anything else by its equality.</summary>
    private static string Differs(ITypeSymbol type, string value, string defaults)
    {
        if (Scalar(type) != null || type.SpecialType == SpecialType.System_String || type.TypeKind == TypeKind.Enum) return $"{value} != {defaults}";
        if (ItemOf(type, out _) != null) return $"!{Scenes}SceneValues.SameItems({value}, {defaults})";
        return $"!global::System.Collections.Generic.EqualityComparer<{TypeOf(type)}>.Default.Equals({value}, {defaults})";
    }

    private static string? ReadList(Code code, ITypeSymbol type, ITypeSymbol item, bool isArray, int depth)
    {
        var typeName = TypeOf(type);
        if (code.Helpers.TryGetValue("read " + typeName, out var known)) return known;
        var itemName = TypeOf(item);
        var read = ReadOf(code, item, "key", IsStruct(item) ? $"new {itemName}()" : "default", depth + 1);
        if (read == null) return null;
        var method = code.Next("ReadList");
        code.Extra.Append("    private static ").Append(typeName).Append(' ').Append(method).Append('(').Append(Scenes).Append("SceneReader reader, ")
            .Append("ref ").Append(Json).AppendLine("Utf8JsonReader json, string key)").AppendLine("    {")
            .Append("        if (json.TokenType == ").Append(Json).AppendLine("JsonTokenType.Null) return null;")
            .AppendLine("        var count = reader.ItemCount(json, key);");
        if (isArray)
            code.Extra.Append("        var items = Items<").Append(itemName).AppendLine(">(count);")
                .AppendLine("        var index = 0;")
                .Append("        while (").Append(Scenes).Append("SceneReader.NextItem(ref json)) items[index++] = ").Append(read).AppendLine(";");
        else
            code.Extra.Append("        var items = new ").Append(typeName).AppendLine("(count);")
                .Append("        while (").Append(Scenes).Append("SceneReader.NextItem(ref json)) items.Add(").Append(read).AppendLine(");");
        code.Extra.AppendLine("        return items;").AppendLine("    }");
        return code.Helpers["read " + typeName] = method;
    }

    private static string? WriteList(Code code, ITypeSymbol type, ITypeSymbol item, int depth)
    {
        var typeName = TypeOf(type);
        if (code.Helpers.TryGetValue("write " + typeName, out var known)) return known;
        var write = WriteOf(code, item, "item", depth + 1);
        if (write == null) return null;
        var method = code.Next("WriteList");
        code.Extra.Append("    private static void ").Append(method).Append('(').Append(Scenes).Append("SceneWriter writer, ").Append(typeName).AppendLine(" items)")
            .AppendLine("    {")
            .AppendLine("        if (items is null)").AppendLine("        {")
            .AppendLine("            writer.Json.WriteNullValue();").AppendLine("            return;").AppendLine("        }")
            .AppendLine("        writer.Json.WriteStartArray();")
            .Append("        foreach (var item in items) { ").Append(write).AppendLine(" }")
            .AppendLine("        writer.Json.WriteEndArray();").AppendLine("    }");
        return code.Helpers["write " + typeName] = method;
    }

    /// <summary>A <c>ref</c> to a struct's field: the field itself when code can write it, else an accessor.</summary>
    private static string Access(Code code, IFieldSymbol field, string owner, bool readOnlyOwner)
    {
        if (field.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal && !field.IsReadOnly && field.AssociatedSymbol == null)
            return owner + "." + field.Name;
        var key = $"field {TypeOf(field.ContainingType)}.{field.Name}";
        if (!code.Helpers.TryGetValue(key, out var accessor))
        {
            accessor = code.Helpers[key] = code.Next("Field");
            code.Extra.Append("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = ")
                .Append(Literal(field.Name)).Append(")] private static extern ref ").Append(TypeOf(field.Type)).Append(' ').Append(accessor)
                .Append("(ref ").Append(TypeOf(field.ContainingType)).AppendLine(" owner);");
        }
        return $"{accessor}(ref {(readOnlyOwner ? $"{UnsafeName}.AsRef(in {owner})" : owner)})";
    }

    private static string? ReadStruct(Code code, INamedTypeSymbol type, int depth)
    {
        var typeName = TypeOf(type);
        if (code.Helpers.TryGetValue("read " + typeName, out var known)) return known;
        var body = new StringBuilder();
        var keys = Fields(type).Select(NameOf).ToList();
        foreach (var field in Fields(type))
        {
            var target = Access(code, field, "value", readOnlyOwner: false);
            var read = ReadOf(code, field.Type, Literal(NameOf(field)), target, depth + 1);
            if (read == null) return null;
            body.Append("        if (").Append(FormerNames.IsAt(NameOf(field), field.AssociatedSymbol ?? field, snakeCase: false, keys)).Append(") { json.Read(); ")
                .Append(target).Append(" = ").Append(read).AppendLine("; return true; }");
        }
        var method = code.Next("ReadStruct");
        code.Extra.Append("    private static bool ").Append(method).Append('(').Append(Scenes).Append("SceneReader reader, ref ")
            .Append(Json).Append("Utf8JsonReader json, ref ").Append(typeName).AppendLine(" value)").AppendLine("    {")
            .Append(body).AppendLine("        return false;").AppendLine("    }");
        return code.Helpers["read " + typeName] = method;
    }

    private static string? WriteStruct(Code code, INamedTypeSymbol type, int depth)
    {
        var typeName = TypeOf(type);
        if (code.Helpers.TryGetValue("write " + typeName, out var known)) return known;
        var body = new StringBuilder();
        foreach (var field in Fields(type))
        {
            var write = WriteOf(code, field.Type, Access(code, field, "value", readOnlyOwner: true), depth + 1);
            if (write == null) return null;
            body.Append("        writer.Json.WritePropertyName(").Append(Literal(NameOf(field))).Append("u8); ").AppendLine(write);
        }
        var method = code.Next("WriteStruct");
        code.Extra.Append("    private static void ").Append(method).Append('(').Append(Scenes).Append("SceneWriter writer, in ").Append(typeName).AppendLine(" value)")
            .AppendLine("    {").AppendLine("        writer.Json.WriteStartObject();").Append(body).AppendLine("        writer.Json.WriteEndObject();").AppendLine("    }");
        return code.Helpers["write " + typeName] = method;
    }

    private static void EmitSaved(SourceProductionContext context, ImmutableArray<SavedInfo?> all)
    {
        if (all.IsDefaultOrEmpty) return;
        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/> by Fluxion.Core.Generators: what each script another project may derive from or close saves.");
        // A partial class is declared more than once.
        foreach (var saved in all.Distinct().OrderBy(saved => saved!.Script, System.StringComparer.Ordinal))
            source.Append("[assembly: ").Append(Scripting).Append("SavedMembers(typeof(").Append(saved!.Script).Append(')').Append(saved.Members).AppendLine(")]");
        context.AddSource("ScriptSavedMembers.g.cs", source.ToString());
    }

    private static void Emit(SourceProductionContext context, ImmutableArray<ScriptInfo?> scripts)
    {
        if (scripts.IsDefaultOrEmpty) return;
        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/> by Fluxion.Core.Generators: each Script's table, its hooks, fields and scene code.");
        source.AppendLine("#pragma warning disable CS0612, CS0618");
        source.AppendLine("namespace Fluxion.Core.Generated;");
        source.AppendLine("file static class ScriptRegistration");
        source.AppendLine("{");
        source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        source.AppendLine("    internal static void Register()");
        source.AppendLine("    {");
        // A partial class is declared more than once.
        var written = new HashSet<string>();
        var described = new List<ScriptInfo>();
        foreach (var script in scripts)
            if (script != null && written.Add(script.TypeName)) described.Add(script);
        FormerNames.Check(context, described.Select(script => (script.TypeName, script.Former, script.Where)));
        var number = 0;
        foreach (var script in described)
        {
            Report(context, script);
            var hooks = $"({Scripting}ScriptHooks){script.Hooks}";
            source.Append("        ").Append(Scripting).Append("ScriptTypes.Add(");
            if (script.Generic) source.Append("new ").Append(Scripting).Append("ScriptType(typeof(").Append(script.TypeName).Append("), ");
            else source.Append("new ").Append(Scripting).Append("ScriptType<").Append(script.TypeName).Append(">(");
            source.Append(Literal(script.Name)).Append(", ").Append(hooks);
            if (script.CanCreate)
                source.Append(", static () => ").Append(script.Make).Append(", Read").Append(number).Append(", Write").Append(number);
            source.Append(')');
            if (script.Hints.Length > 0 || script.Hears.Length > 0 || script.Fields.Length > 0 || script.Answers.Length > 0)
            {
                source.AppendLine().AppendLine("        {");
                if (script.Hints.Length > 0) source.Append("            Hints = ").Append(script.Hints).AppendLine(",");
                if (script.Hears.Length > 0)
                {
                    source.AppendLine("            Hears = static script =>").AppendLine("            {");
                    foreach (var message in script.Hears.Split(','))
                        source.Append("                ").Append(Scripting).Append("Scripts.Hear<").Append(message).AppendLine(">(script);");
                    source.AppendLine("            },");
                }
                if (script.Fields.Length > 0) source.AppendLine("            Fields =").AppendLine("            [").Append(script.Fields).AppendLine("            ],");
                if (script.Answers.Length > 0) source.AppendLine("            Answers =").AppendLine("            [").Append(script.Answers).AppendLine("            ],");
                source.Append("        }");
            }
            source.AppendLine(");");
            number++;
        }
        source.AppendLine("    }");
        source.AppendLine();
        source.AppendLine("    private static T[] Items<T>(int count) => new T[count];");
        number = 0;
        foreach (var script in described)
        {
            if (script.CanCreate)
            {
                source.Append(script.Extra);
                source.Append("    private static bool Read").Append(number).Append('(').Append(Scenes).Append("SceneReader reader, ref ").Append(Json)
                      .Append("Utf8JsonReader json, ").Append(script.TypeName).AppendLine(" script)").AppendLine("    {")
                      .Append(script.Read).AppendLine("        return false;").AppendLine("    }");
                source.Append("    private static void Write").Append(number).Append('(').Append(Scenes).Append("SceneWriter writer, ").Append(script.TypeName)
                      .Append(" script, ").Append(script.TypeName).AppendLine(" defaults)").AppendLine("    {").Append(script.Write).AppendLine("    }");
            }
            number++;
        }
        source.AppendLine("}");
        context.AddSource("ScriptRegistration.g.cs", source.ToString());
    }

    private static void Report(SourceProductionContext context, ScriptInfo script)
    {
        foreach (var line in script.Problems.Split(['\n'], System.StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.TrimEnd('\r').Split('\t');
            if (parts[0] == NotHeardKind) context.ReportDiagnostic(Diagnostic.Create(NotHeard, script.Where, script.Name, parts[1]));
            else if (parts[0] == NotMadeKind) context.ReportDiagnostic(Diagnostic.Create(NotMade, script.Where, script.Name));
            else context.ReportDiagnostic(Diagnostic.Create(LeftOut, script.Where, script.Name, parts[1], parts[2]));
        }
    }
}
