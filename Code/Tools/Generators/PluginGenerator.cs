// SPDX-License-Identifier: MIT OR Apache-2.0
// The plugins of an assembly, and the settings sections of the engine, the
// game and the plugins, written down at compile time: each GamePlugin with
// its attributes, its id (its namespace's last part, its folder), the
// services in its namespace with what their constructors ask for, the
// systems in its namespace that can be made with nothing, and every
// [ProjectSettings] class with a reader and a writer for its fields. So is every
// [ImportSettings] class, how a kind of files is brought in, every [AssetFields]
// class, what a kind of files is read into, and every FileFormat, what reads a
// kind of files. A module
// initializer hands them to the engine, and calls the same of every
// referenced assembly, so an executable brings in its plugins' assemblies'.
// Nothing is looked up when the game runs, so it runs compiled ahead of time.
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fluxion.Core.Generators;

[Generator(LanguageNames.CSharp)]
public sealed partial class PluginGenerator : IIncrementalGenerator
{
    private const string GamePluginName = "Fluxion.Core.Plugins.GamePlugin";
    private const string GameServiceName = "Fluxion.Core.Plugins.GameService";
    private const string GameSystemName = "Fluxion.Core.World.GameSystem";
    private const string FileFormatName = "Fluxion.Core.Assets.FileFormat";
    private const string PluginAttributeName = "Fluxion.Core.Plugins.PluginAttribute";
    private const string DependsOnName = "Fluxion.Core.Plugins.DependsOnAttribute";
    private const string UsesIfPresentName = "Fluxion.Core.Plugins.UsesIfPresentAttribute";
    private const string SettingsAttributeName = "Fluxion.Core.Project.ProjectSettingsAttribute";
    private const string ImportAttributeName = "Fluxion.Core.Assets.ImportSettingsAttribute";
    private const string SecretName = "Fluxion.Core.Project.SecretAttribute";
    private const string ApplicationName = "Fluxion.Core.Application.GameApplication";
    private const string ContextName = "Fluxion.Core.Plugins.PluginContext";
    private const string SettingValueName = "Fluxion.Core.Project.ISettingValue<";
    /// <summary>The types SettingsValues has a TryRead and a Write of its own for.</summary>
    private static readonly string[] ReadApart = ["System.Numerics.Vector2", "System.Numerics.Vector3", "System.Numerics.Vector4", "Fluxion.Core.Graphics.Color", "Fluxion.Core.Assets.AssetId"];
    private const string GeneratedNamespace = "Fluxion.Generated";
    private const string ClassPrefix = "PluginsOf_";
    private const string Plugins = "global::Fluxion.Core.Plugins.";
    private const string Project = "global::Fluxion.Core.Project.";
    private const string Assets = "global::Fluxion.Core.Assets.";

    private static readonly DiagnosticDescriptor CannotRegister = new(
        "FXCORE002", "A plugin part that cannot be registered", "{0} cannot be registered: {1}",
        "Fluxion.Core", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private enum Kind { Plugin, Service, Settings, Import, Asset, Format, System }

    /// <summary>One type of interest, already written as the code that registers it, with its namespace to find its
    /// plugin by, and what the plugin's own line needs.</summary>
    private sealed record Part(Kind Kind, string TypeName, string Namespace, string Code, string? Problem, Location? Where,
        string PluginId = "", string[]? Needs = null)
    {
        /// <summary>What a plugin was called before.</summary>
        public string[] FormerIds { get; init; } = System.Array.Empty<string>();

        /// <summary>The classes its code calls, by their names: one that two parts need is written once.</summary>
        public IReadOnlyDictionary<string, string> Classes { get; init; } = new Dictionary<string, string>();
    }

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var parts = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is ClassDeclarationSyntax { BaseList: not null } or ClassDeclarationSyntax { AttributeLists.Count: > 0 },
            static (declared, token) => Describe(declared, token));
        var referenced = context.CompilationProvider.Select(static (compilation, _) =>
            (Name: compilation.AssemblyName ?? "Assembly", Calls: string.Join("\n", ReferencedRegistrations(compilation))));
        context.RegisterSourceOutput(parts.Where(static part => part != null).Collect().Combine(referenced),
            static (output, input) => Emit(output, input.Left!, input.Right.Name, input.Right.Calls));
    }

    private static IEnumerable<string> ReferencedRegistrations(Compilation compilation)
    {
        foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            var space = assembly.GlobalNamespace;
            foreach (var step in GeneratedNamespace.Split('.'))
            {
                space = space?.GetNamespaceMembers().FirstOrDefault(inner => inner.Name == step);
                if (space == null) break;
            }
            if (space == null) continue;
            foreach (var type in space.GetTypeMembers())
                if (type.Name.StartsWith(ClassPrefix, StringComparison.Ordinal) && type.DeclaredAccessibility == Accessibility.Public)
                    yield return $"global::{GeneratedNamespace}.{type.Name}.Register();";
        }
    }

    private static bool Derives(INamedTypeSymbol type, string baseName)
    {
        for (var at = type.BaseType; at != null; at = at.BaseType)
            if (at.ToDisplayString() == baseName) return true;
        return false;
    }

    private static string TypeOf(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static string NamespaceOf(INamedTypeSymbol type) =>
        type.ContainingNamespace is { IsGlobalNamespace: false } space ? space.ToDisplayString() : "";

    /// <summary>A plugin's id: the last part of its namespace, which is its folder.</summary>
    private static string IdOf(INamedTypeSymbol plugin)
    {
        var space = NamespaceOf(plugin);
        return space.Length == 0 ? "" : space.Substring(space.LastIndexOf('.') + 1);
    }

    private static string? Unreachable(INamedTypeSymbol type)
    {
        for (var at = type; at != null; at = at.ContainingType)
            if (at.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected) return at.Name;
        return null;
    }

    private static AttributeData? AttributeOf(ISymbol symbol, string name) =>
        symbol.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString() == name);

    private static Part? Describe(GeneratorSyntaxContext declared, CancellationToken token)
    {
        if (declared.SemanticModel.GetDeclaredSymbol(declared.Node, token) is not INamedTypeSymbol type || type.IsAbstract || type.IsGenericType)
            return null;
        // A partial class is declared more than once: described at its first declaration only.
        if (type.DeclaringSyntaxReferences.Length > 1 && type.DeclaringSyntaxReferences[0].GetSyntax(token) != declared.Node) return null;
        var where = type.Locations.FirstOrDefault();
        var typeName = TypeOf(type);
        var space = NamespaceOf(type);
        if (AttributeOf(type, SettingsAttributeName) is { } settings) return DescribeSettings(type, settings, typeName, space, where);
        if (AttributeOf(type, ImportAttributeName) is { } import) return DescribeImport(type, import, typeName, space, where);
        if (AttributeOf(type, AssetFieldsName) is { } asset) return DescribeAsset(type, asset, typeName, space, where);
        if (Derives(type, GamePluginName)) return DescribePlugin(type, typeName, space, where);
        if (Derives(type, GameServiceName)) return DescribeService(type, typeName, space, where);
        if (Derives(type, FileFormatName)) return DescribeFormat(type, typeName, space, where);
        if (Derives(type, GameSystemName) && Unreachable(type) == null
            && type.InstanceConstructors.Any(made => made.Parameters.Length == 0 && made.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal))
            return new Part(Kind.System, typeName, space, $"static () => new {typeName}()", null, where);
        return null;
    }

    private static Part DescribeFormat(INamedTypeSymbol type, string typeName, string space, Location? where) =>
        new(Kind.Format, typeName, space, $"new {typeName}()", Unreachable(type) is { } hidden ? $"{hidden} is private or protected"
            : type.InstanceConstructors.Any(made => made.Parameters.Length == 0 && made.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal) ? null
            : "a file format needs a constructor that takes nothing", where);

    private static Part DescribePlugin(INamedTypeSymbol type, string typeName, string space, Location? where)
    {
        if (Unreachable(type) is { } hidden) return new(Kind.Plugin, typeName, space, "", $"{hidden} is private or protected", where);
        var id = IdOf(type);
        if (id.Length == 0) return new(Kind.Plugin, typeName, space, "", "a plugin needs a namespace of its own, whose last part is its folder", where);
        string name = type.Name, version = "", engine = "", description = "";
        var leaveOut = new List<string>();
        var graphics = 0;
        if (AttributeOf(type, PluginAttributeName) is { } plugin)
        {
            if (plugin.ConstructorArguments.Length > 0 && plugin.ConstructorArguments[0].Value is string given) name = given;
            foreach (var named in plugin.NamedArguments)
            {
                if (named.Key == "Version" && named.Value.Value is string givenVersion) version = givenVersion;
                else if (named.Key == "MinimumEngine" && named.Value.Value is string givenEngine) engine = givenEngine;
                else if (named.Key == "Description" && named.Value.Value is string givenDescription) description = givenDescription;
                else if (named.Key == "Graphics" && named.Value.Value is int givenGraphics) graphics = givenGraphics;
                else if (named.Key == "LeaveOut" && !named.Value.IsNull)
                    leaveOut.AddRange(named.Value.Values.Select(value => value.Value as string).Where(value => value != null)!);
            }
        }
        var depends = new List<string>();
        var uses = new List<string>();
        foreach (var attribute in type.GetAttributes())
        {
            var attributeName = attribute.AttributeClass?.ToDisplayString();
            if (attributeName != DependsOnName && attributeName != UsesIfPresentName) continue;
            if (attribute.ConstructorArguments.Length == 0 || attribute.ConstructorArguments[0].Value is not INamedTypeSymbol other || !Derives(other, GamePluginName))
                return new(Kind.Plugin, typeName, space, "", $"[{attribute.AttributeClass?.Name}] names no plugin", where);
            if (attributeName == UsesIfPresentName)
            {
                uses.Add(Literal(IdOf(other)));
                continue;
            }
            var minimum = attribute.NamedArguments.FirstOrDefault(named => named.Key == "MinimumVersion").Value.Value as string ?? "";
            depends.Add($"new {Plugins}PluginDependency({Literal(IdOf(other))}, {Literal(minimum)})");
        }
        var code = $"{Literal(id)}, typeof({typeName}), {Literal(name)}, {Literal(version)}, {Literal(engine)}, {Literal(description)}, "
                 + $"{Array("string", leaveOut.Select(Literal))}, (global::Fluxion.Rhi.Backend){graphics}, static () => new {typeName}(), "
                 + $"{Array(Plugins + "PluginDependency", depends)}, {Array("string", uses)}";
        return new(Kind.Plugin, typeName, space, code, null, where, id) { FormerIds = FormerNames.Of(type).ToArray() };
    }

    private static Part DescribeService(INamedTypeSymbol type, string typeName, string space, Location? where)
    {
        if (Unreachable(type) is { } hidden) return new(Kind.Service, typeName, space, "", $"{hidden} is private or protected", where);
        var made = type.InstanceConstructors.Where(constructor => constructor.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal)
            .OrderByDescending(constructor => constructor.Parameters.Length).FirstOrDefault();
        if (made == null) return new(Kind.Service, typeName, space, "", "it has no public or internal constructor", where);
        var arguments = new List<string>();
        var needs = new List<string>();
        foreach (var parameter in made.Parameters)
        {
            var asked = parameter.Type as INamedTypeSymbol;
            var askedName = asked == null ? "" : TypeOf(asked);
            if (asked != null && AttributeOf(asked, SettingsAttributeName) != null) arguments.Add($"context.Settings<{askedName}>()");
            else if (asked != null && Derives(asked, GameServiceName))
            {
                arguments.Add($"context.Service<{askedName}>()");
                needs.Add(askedName);
            }
            else if (asked?.ToDisplayString() == ApplicationName)
                arguments.Add("context.Application ?? throw new global::System.InvalidOperationException(\"" + type.Name + " needs an application\")");
            else if (asked?.ToDisplayString() == ContextName) arguments.Add("context");
            else
                return new(Kind.Service, typeName, space, "", $"its constructor asks for {parameter.Type.Name}, which is no settings section, service, application or plugin context", where);
        }
        var code = $"new {Plugins}ServiceDescriptor(typeof({typeName}), static context => new {typeName}({string.Join(", ", arguments)}))";
        return new(Kind.Service, typeName, space, code, null, where, Needs: needs.ToArray());
    }

    private static Part DescribeSettings(INamedTypeSymbol type, AttributeData attribute, string typeName, string space, Location? where)
    {
        if (Unreachable(type) is { } hidden) return new(Kind.Settings, typeName, space, "", $"{hidden} is private or protected", where);
        if (!type.InstanceConstructors.Any(made => made.Parameters.Length == 0 && made.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal))
            return new(Kind.Settings, typeName, space, "", "a settings section needs a constructor that takes nothing", where);
        var section = attribute.ConstructorArguments.Length > 0 ? attribute.ConstructorArguments[0].Value as string ?? "" : "";
        var label = attribute.NamedArguments.FirstOrDefault(named => named.Key == "Label").Value.Value as string ?? section;
        var fields = new List<string>();
        var reads = new StringBuilder();
        var writes = new StringBuilder();
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
        {
            if (field.IsStatic || field.IsConst || field.IsReadOnly || field.DeclaredAccessibility != Accessibility.Public) continue;
            var key = SnakeCase(field.Name);
            var secret = AttributeOf(field, SecretName) != null;
            var read = ReadOf(field.Type, field.NullableAnnotation, "settings." + field.Name, $"{Project}SettingsValues.PassedOver({Literal(section)}, {Literal(key)}, value);");
            var write = WriteOf(field.Type, "settings." + field.Name, key);
            if (read == null || write == null)
                return new(Kind.Settings, typeName, space, "", $"its field {field.Name} is a {field.Type.Name}, which a settings file does not hold", where);
            fields.Add($"new {Project}SettingField({Literal(key)}, {Literal(field.Name)}, typeof({TypeOf(field.Type)}), {(secret ? "true" : "false")}, {HintsOf(field)})");
            var when = secret ? "secrets" : "!secrets";
            reads.Append("if (").Append(when).Append(" && section.TryGetProperty(").Append(Literal(key)).Append(", out var value_").Append(field.Name)
                 .Append(")) { var value = value_").Append(field.Name).Append("; ").Append(read).Append(" } ");
            writes.Append("if (").Append(when).Append(") { ").Append(write).Append(" } ");
        }
        var code = $"new {Project}SettingsDescriptor(typeof({typeName}), {Literal(section)}, {Literal(label)}, __FLUXION_PLUGIN__, {HintsOf(type)}, "
                 + $"{Array(Project + "SettingField", fields)}, static () => new {typeName}(), "
                 + $"static (target, section, secrets) => {{ var settings = ({typeName})target; {reads}}}, "
                 + $"static (target, writer, secrets) => {{ var settings = ({typeName})target; {writes}}})";
        return new(Kind.Settings, typeName, space, code, null, where);
    }

    private static Part DescribeImport(INamedTypeSymbol type, AttributeData attribute, string typeName, string space, Location? where)
    {
        Part Wrong(string problem) => new(Kind.Import, typeName, space, "", problem, where);
        if (Unreachable(type) is { } hidden) return Wrong($"{hidden} is private or protected");
        if (!type.InstanceConstructors.Any(made => made.Parameters.Length == 0 && made.DeclaredAccessibility == Accessibility.Public))
            return Wrong("import settings need a public constructor that takes nothing");
        if (attribute.ConstructorArguments.Length < 2 || attribute.ConstructorArguments[0].Value is not string kind) return Wrong("[ImportSettings] says no kind of files");
        var endings = attribute.ConstructorArguments[1].Values.Select(ending => ending.Value as string).OfType<string>().ToList();
        if (endings.FirstOrDefault(ending => !ending.StartsWith(".", StringComparison.Ordinal)) is { } bare) return Wrong($"an ending begins with a dot, and {bare} does not");
        var held = type.GetMembers().OfType<IFieldSymbol>()
            .Where(field => !field.IsStatic && !field.IsConst && !field.IsReadOnly && field.DeclaredAccessibility == Accessibility.Public).ToList();
        var keys = new HashSet<string>(held.Select(field => SnakeCase(field.Name)));
        var fields = new List<string>();
        var reads = new StringBuilder();
        var writes = new StringBuilder();
        foreach (var field in held)
        {
            var key = SnakeCase(field.Name);
            var write = WriteOf(field.Type, "settings." + field.Name, key);
            if (ReadOf(field.Type, field.NullableAnnotation, "settings." + field.Name, $"{Assets}ImportSettingsCatalog.PassedOver(file, {Literal(key)}, value);") is not { } read || write == null)
                return Wrong($"its field {field.Name} is a {field.Type.Name}, which a settings file does not hold");
            fields.Add($"new {Assets}ImportField({Literal(key)}, {Literal(field.Name)}, typeof({TypeOf(field.Type)}), {HintsOf(field)})");
            // The key it has now goes before one it had, and a former one that is another field's by now is that field's.
            var found = new[] { key }.Concat(FormerNames.Of(field).Select(SnakeCase).Where(former => !keys.Contains(former)))
                .Select(name => $"json.TryGetProperty({Literal(name)}, out var value)").ToList();
            reads.Append("{ if (").Append(string.Join(" || ", found.Select((condition, at) => at == 0 ? condition : condition.Replace("out var value", "out value")))).Append(") { ").Append(read).Append(" } } ");
            writes.Append("{ ").Append(write).Append(" } ");
        }
        var code = $"new {Assets}ImportSettingsDescriptor(typeof({typeName}), {Literal(kind)}, {Array("string", endings.Select(Literal))}, __FLUXION_PLUGIN__, {HintsOf(type)}, "
                 + $"{Array(Assets + "ImportField", fields)}, static () => new {typeName}(), "
                 + $"static (target, json, file) => {{ var settings = ({typeName})target; {reads}}}, "
                 + $"static (target, writer) => {{ var settings = ({typeName})target; {writes}}})";
        return new(Kind.Import, typeName, space, code, null, where);
    }

    private static string HintsOf(ISymbol member) => ApiGenerator.HintsOf(member) ?? "global::Fluxion.Core.Scripting.FieldHints.None";

    /// <summary>The value read into <paramref name="target"/>, or a warning where the file has something else there.</summary>
    private static string? ReadOf(ITypeSymbol type, NullableAnnotation annotation, string target, string passedOver)
    {
        var held = HeldBy(type);
        if (TakeOf(held, target) is not { } take) return null;
        var holdsNone = !SymbolEqualityComparer.Default.Equals(held, type) || type is IArrayTypeSymbol && annotation == NullableAnnotation.Annotated;
        var nothing = !holdsNone ? "" : $"if (value.ValueKind == global::System.Text.Json.JsonValueKind.Null) {target} = null; else ";
        return $"{nothing}{take} else {passedOver}";
    }

    /// <summary>What a nullable field holds when it holds something; any other field's own type.</summary>
    private static ITypeSymbol HeldBy(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;

    private static bool IsReadApart(ITypeSymbol type) => ReadApart.Contains(type.ToDisplayString());

    private static bool IsSettingValue(ITypeSymbol type) =>
        type.AllInterfaces.Any(implemented => implemented.OriginalDefinition.ToDisplayString().StartsWith(SettingValueName, StringComparison.Ordinal));

    /// <summary>An <c>if</c> that takes the value where it is one of the type's; null for a type no settings file holds.</summary>
    private static string? TakeOf(ITypeSymbol type, string target)
    {
        switch (type.SpecialType)
        {
            case SpecialType.System_String:
                return $"if (value.ValueKind == global::System.Text.Json.JsonValueKind.String) {target} = value.GetString()!;";
            case SpecialType.System_Boolean:
                return $"if (value.ValueKind is global::System.Text.Json.JsonValueKind.True or global::System.Text.Json.JsonValueKind.False) {target} = value.GetBoolean();";
            case SpecialType.System_Int32: return Number(target, "Int32");
            case SpecialType.System_UInt32: return Number(target, "UInt32");
            case SpecialType.System_Int64: return Number(target, "Int64");
            case SpecialType.System_UInt64: return Number(target, "UInt64");
            case SpecialType.System_Int16: return Number(target, "Int16");
            case SpecialType.System_UInt16: return Number(target, "UInt16");
            case SpecialType.System_Byte: return Number(target, "Byte");
            case SpecialType.System_Single: return Number(target, "Single");
            case SpecialType.System_Double: return Number(target, "Double");
        }
        if (type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_String })
            return $"if ({Project}SettingsValues.Strings(value) is {{ }} strings) {target} = strings;";
        if (type is IArrayTypeSymbol { ElementType: var element } && IsSettingValue(element))
            return $"if ({Project}SettingsValues.TryReadAll<{TypeOf(element)}>(value, out var values)) {target} = values;";
        if (type is IArrayTypeSymbol { ElementType: INamedTypeSymbol { TypeKind: TypeKind.Enum } listed })
            return $"if ({Project}SettingsValues.TryReadNames<{TypeOf(listed)}>(value, static name => {MemberOf(listed, "name")}, out var members)) {target} = members;";
        if (type is IArrayTypeSymbol { ElementType: var part } && IsReadApart(part))
            return $"if ({Project}SettingsValues.TryReadEach(value, static (global::System.Text.Json.JsonElement item, out {TypeOf(part)} one) => {Project}SettingsValues.TryRead(item, out one), out {TypeOf(part)}[] parts)) {target} = parts;";
        if (IsSettingValue(type)) return $"if ({Project}SettingsValues.TryRead<{TypeOf(type)}>(value, out var made)) {target} = made;";
        if (IsReadApart(type)) return $"if ({Project}SettingsValues.TryRead(value, out {TypeOf(type)} part)) {target} = part;";
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumeration)
            return $"if ({MemberOf(enumeration, "(value.ValueKind == global::System.Text.Json.JsonValueKind.String ? value.GetString() : null)")} is {{ }} member) {target} = member;";
        return null;
    }

    /// <summary>An enum's member by the name a file has for it, null for a name of none.</summary>
    private static string MemberOf(INamedTypeSymbol enumeration, string name)
    {
        var members = string.Concat(enumeration.GetMembers().OfType<IFieldSymbol>().Where(member => member.IsConst)
            .Select(member => $"{Literal(SnakeCase(member.Name))} => {TypeOf(enumeration)}.{member.Name}, "));
        return $"{name} switch {{ {members}_ => ({TypeOf(enumeration)}?)null }}";
    }

    /// <summary>The name a file has for an enum's member.</summary>
    private static string NameOf(INamedTypeSymbol enumeration, string member)
    {
        var names = string.Concat(enumeration.GetMembers().OfType<IFieldSymbol>().Where(named => named.IsConst)
            .Select(named => $"{TypeOf(enumeration)}.{named.Name} => {Literal(SnakeCase(named.Name))}, "));
        return $"{member} switch {{ {names}_ => {member}.ToString() }}";
    }

    private static string Number(string target, string kind) =>
        $"if (value.ValueKind == global::System.Text.Json.JsonValueKind.Number && value.TryGet{kind}(out var number)) {target} = number;";

    private static string? WriteOf(ITypeSymbol type, string source, string key)
    {
        // Nothing is written of a field that holds none.
        if (HeldBy(type) is var held && !SymbolEqualityComparer.Default.Equals(held, type))
            return WriteOf(held, "held", key) is { } write ? $"if ({source} is {{ }} held) {{ {write} }}" : null;
        switch (type.SpecialType)
        {
            case SpecialType.System_String: return $"writer.WriteString({Literal(key)}, {source});";
            case SpecialType.System_Boolean: return $"writer.WriteBoolean({Literal(key)}, {source});";
            case SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64
                or SpecialType.System_Int16 or SpecialType.System_UInt16 or SpecialType.System_Byte or SpecialType.System_Single
                or SpecialType.System_Double:
                return $"writer.WriteNumber({Literal(key)}, {source});";
        }
        if (type is IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_String })
            return $"{Project}SettingsValues.WriteStrings(writer, {Literal(key)}, {source});";
        if (type is IArrayTypeSymbol { ElementType: var element } && IsSettingValue(element)) return $"{Project}SettingsValues.WriteAll(writer, {Literal(key)}, {source});";
        if (type is IArrayTypeSymbol { ElementType: var part } && IsReadApart(part))
            return $"{Project}SettingsValues.WriteEach(writer, {Literal(key)}, {source}, static (into, one) => {Project}SettingsValues.WriteOne(into, one));";
        if (IsSettingValue(type)) return $"writer.WritePropertyName({Literal(key)}); {Project}SettingsValues.WriteOne(writer, {source});";
        if (IsReadApart(type)) return $"writer.WritePropertyName({Literal(key)}); {Project}SettingsValues.WriteOne(writer, {source});";
        if (type is IArrayTypeSymbol { ElementType: INamedTypeSymbol { TypeKind: TypeKind.Enum } listed })
            return $"{Project}SettingsValues.WriteNames(writer, {Literal(key)}, {source}, static member => {NameOf(listed, "member")});";
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumeration) return $"writer.WriteString({Literal(key)}, {NameOf(enumeration, source)});";
        return null;
    }

    /// <summary>GameId as game_id, HTTPPort as http_port, Physics2D as physics_2d, D3D11 as d3d11, F5 as f5: a project
    /// file's keys and enum values. A number starts a word of its own, unless the word before it is a single letter or
    /// has a number already; a capital after a number goes on with it, unless a word starts there.</summary>
    private static string SnakeCase(string name)
    {
        var built = new StringBuilder();
        var wordLength = 0;
        var numbered = false;
        for (var at = 0; at < name.Length; at++)
        {
            var letter = name[at];
            var startsWord = at + 1 < name.Length && char.IsLower(name[at + 1]);
            var breaks = char.IsUpper(letter) ? at > 0 && (char.IsLower(name[at - 1]) || startsWord) : char.IsDigit(letter) && wordLength > 1 && !numbered;
            if (breaks && name[at - 1] != '_')
            {
                built.Append('_');
                (wordLength, numbered) = (0, false);
            }
            built.Append(char.ToLowerInvariant(letter));
            (wordLength, numbered) = letter == '_' ? (0, false) : (wordLength + 1, numbered || char.IsDigit(letter));
        }
        return built.ToString();
    }

    private static string Literal(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static string Array(string elementType, IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count == 0 ? $"global::System.Array.Empty<{elementType}>()" : $"new {elementType}[] {{ {string.Join(", ", list)} }}";
    }

    private static string ClassName(string assembly) =>
        ClassPrefix + new string(assembly.Select(letter => char.IsLetterOrDigit(letter) ? letter : '_').ToArray());

    /// <summary>A type's plugin: the one whose namespace it is in, the longest such; null for none.</summary>
    private static Part? PluginOf(string space, List<Part> plugins) =>
        plugins.Where(plugin => space == plugin.Namespace || space.StartsWith(plugin.Namespace + ".", StringComparison.Ordinal))
               .OrderByDescending(plugin => plugin.Namespace.Length).FirstOrDefault();

    private static void Emit(SourceProductionContext output, ImmutableArray<Part?> found, string assembly, string referenced)
    {
        var parts = new List<Part>();
        foreach (var part in found)
        {
            if (part == null) continue;
            if (part.Problem != null) output.ReportDiagnostic(Diagnostic.Create(CannotRegister, part.Where, part.TypeName, part.Problem));
            else parts.Add(part);
        }
        var plugins = parts.Where(part => part.Kind == Kind.Plugin).ToList();
        var settings = parts.Where(part => part.Kind is Kind.Settings or Kind.Import or Kind.Asset).ToList();
        var formats = parts.Where(part => part.Kind == Kind.Format).ToList();
        if (plugins.Count == 0 && settings.Count == 0 && formats.Count == 0 && referenced.Length == 0) return;

        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/> by Fluxion.Core.Generators: the plugins and settings sections of this assembly.");
        source.Append("namespace ").Append(GeneratedNamespace).AppendLine(";");
        source.AppendLine();
        source.AppendLine("/// <summary>Hands this assembly's plugins and settings sections to the engine, and those of the assemblies it uses.</summary>");
        source.Append("public static class ").AppendLine(ClassName(assembly));
        source.AppendLine("{");
        source.AppendLine("    private static bool _registered;");
        source.AppendLine();
        source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        source.AppendLine("    internal static void Initialize() => Register();");
        source.AppendLine();
        source.AppendLine("    public static void Register()");
        source.AppendLine("    {");
        source.AppendLine("        if (_registered) return;");
        source.AppendLine("        _registered = true;");
        foreach (var call in referenced.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)) source.Append("        ").AppendLine(call);
        foreach (var section in settings)
        {
            var plugin = PluginOf(section.Namespace, plugins);
            source.Append("        ").Append(section.Kind switch { Kind.Import => Assets + "ImportSettingsCatalog", Kind.Asset => Assets + "AssetFieldsCatalog", _ => Project + "SettingsCatalog" }).Append(".Add(")
                  .Append(section.Code.Replace("__FLUXION_PLUGIN__", plugin == null ? "null" : Literal(plugin.PluginId))).AppendLine(");");
        }
        foreach (var format in formats) source.Append("        ").Append(Assets).Append("FileFormats.Add(").Append(format.Code).AppendLine(");");
        foreach (var plugin in plugins)
        {
            var services = OrderServices(parts.Where(part => part.Kind == Kind.Service && PluginOf(part.Namespace, plugins) == plugin).ToList());
            var systems = parts.Where(part => part.Kind == Kind.System && PluginOf(part.Namespace, plugins) == plugin).Select(part => part.Code);
            source.Append("        ").Append(Plugins).Append("PluginCatalog.Add(new ").Append(Plugins).Append("PluginDescriptor(").Append(plugin.Code)
                  .Append(", ").Append(Array(Plugins + "ServiceDescriptor", services.Select(service => service.Code)))
                  .Append(", ").Append(Array("global::System.Func<global::Fluxion.Core.World.GameSystem>", systems)).Append(")")
                  .Append(plugin.FormerIds.Length == 0 ? "" : $" {{ FormerIds = {Array("string", plugin.FormerIds.Select(Literal))} }}").AppendLine(");");
        }
        source.AppendLine("    }");
        foreach (var (_, code) in settings.SelectMany(part => part.Classes).GroupBy(written => written.Key).Select(same => (same.Key, same.First().Value))) source.AppendLine().AppendLine(code);
        source.AppendLine("}");
        output.AddSource("PluginRegistration.g.cs", source.ToString());
    }

    /// <summary>A plugin's services, each after the services of its own plugin its constructor asks for.</summary>
    private static List<Part> OrderServices(List<Part> services)
    {
        var ordered = new List<Part>();
        var placing = new HashSet<string>();
        void Place(Part service)
        {
            if (ordered.Contains(service) || !placing.Add(service.TypeName)) return;
            foreach (var needed in service.Needs ?? System.Array.Empty<string>())
                if (services.FirstOrDefault(other => other.TypeName == needed) is { } other) Place(other);
            ordered.Add(service);
        }
        foreach (var service in services.OrderBy(service => service.TypeName, StringComparer.Ordinal)) Place(service);
        return ordered;
    }
}
