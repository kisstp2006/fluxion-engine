// SPDX-License-Identifier: MIT OR Apache-2.0
// An assembly's part of the scripting API, written at compile time and handed to ScriptApiParts by a module
// initializer: the members of [ScriptApi] types and the [ScriptApi] members of others, every [Component] and [Message]
// struct, and every [ScriptHook]; each with the summary of its doc comment. What a script calls is a method written
// here that unpacks the arguments, so nothing is asked by reflection. Nothing of the engine is named here: a type says
// how a script holds it (IScriptHandle, IScriptCurrent), and a struct is a record of its fields. A member of a type no
// script holds is left out, and FXCORE006, an info, says why. The part's stamp, a hash of all of it, is the assembly's
// ScriptApiStamp; an assembly built against others carries theirs as BuiltAgainst, which a module is checked by when
// it loads.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using Fluxion.Plugins.Scripting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Fluxion.Core.Generators.SceneGenerator;

namespace Fluxion.Core.Generators;

[Generator(LanguageNames.CSharp)]
public sealed class ApiGenerator : IIncrementalGenerator
{
    /// <summary>FNV-1a's start and multiplier.</summary>
    private const ulong HashStart = 14695981039346656037UL, HashPrime = 1099511628211UL;
    private const string ScriptApiName = "Fluxion.Core.Scripting.ScriptApiAttribute";
    private const string HookName = "Fluxion.Core.Scripting.ScriptHookAttribute";
    private const string ComponentName = "Fluxion.Ecs.ComponentAttribute";
    private const string MessageName = "Fluxion.Core.Messages.MessageAttribute";
    private const string StampName = "Fluxion.Core.Scripting.ScriptApiStampAttribute";
    private const string HandleName = "Fluxion.Core.Scripting.IScriptHandle<TSelf>";
    private const string CurrentName = "Fluxion.Core.Scripting.IScriptCurrent<TSelf>";
    private const string PureName = "System.Diagnostics.Contracts.PureAttribute";
    private const string FieldHintName = "Fluxion.Core.Scripting.FieldHintAttribute";
    private const string NodeName = "Fluxion.Core.Scripting.GraphNodeAttribute";
    private const string FilterName = "Fluxion.Core.Scripting.AssetFilterAttribute";
    private const string ResultName = "Fluxion.Core.Scripting.ResultAttribute";
    private const string ReadOnlyName = "System.ComponentModel.ReadOnlyAttribute", BrowsableName = "System.ComponentModel.BrowsableAttribute";
    private const string ScriptWaitName = "Fluxion.Core.Scripting.ScriptWait";
    /// <summary>The generic ones by their definitions, which give something in the end.</summary>
    private static readonly string[] Tasks = ["System.Threading.Tasks.Task", "System.Threading.Tasks.ValueTask"], TasksOf = ["System.Threading.Tasks.Task<TResult>", "System.Threading.Tasks.ValueTask<TResult>"];
    private const string UuidName = "Fluxion.Id.Uuid";
    /// <summary>An entity's id, which is the handle a script holds it by.</summary>
    private const string EntityIdName = "Fluxion.Ecs.EntityId", EntityName = "Fluxion.Core.World.Entity";
    private const string DesignerNamespace = "System.ComponentModel";
    private const string Scripting = "global::Fluxion.Core.Scripting.";
    private const string Call = Scripting + "ApiCall.";
    private const string Timed = Scripting + "TimedCalls.";
    private const string SetterStart = "Set";
    private const string Unsafe = "global::System.Runtime.CompilerServices.Unsafe";
    private const string Placeholder = "@ID@";
    /// <summary>The last is between what makes a class and what is said of it behind its methods.</summary>
    private const char Separator = '\u001f', EntryEnd = '\u001e', ClassEnd = '\u001d';
    private const char TypeEntry = 'T', FunctionEntry = 'F', ClassEntry = 'K', ComponentEntry = 'C', EventEntry = 'E', HookEntry = 'H';
    private const int MostDepth = 8;

    private static readonly DiagnosticDescriptor LeftOut = new(
        "FXCORE006", "A member the scripting API leaves out", "{0} is left out of the scripting API: {1}",
        "Fluxion.Core", DiagnosticSeverity.Info, isEnabledByDefault: true);

    /// <summary>What one attributed type or member gives the part: its entries (a kind, the class it is of, its name,
    /// its code, the code it needs beside it and the text the stamp hashes), and what is left out and why.</summary>
    internal sealed record Given(string Entries, string Problems, Location? Where);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var components = context.SyntaxProvider.ForAttributeWithMetadataName(ComponentName, static (_, _) => true,
            static (attributed, _) => DescribeStruct(attributed, isComponent: true));
        var messages = context.SyntaxProvider.ForAttributeWithMetadataName(MessageName, static (_, _) => true,
            static (attributed, _) => DescribeStruct(attributed, isComponent: false));
        var apis = context.SyntaxProvider.ForAttributeWithMetadataName(ScriptApiName, static (_, _) => true, static (attributed, _) => DescribeApi(attributed));
        var hooks = context.SyntaxProvider.ForAttributeWithMetadataName(HookName, static (_, _) => true, static (attributed, _) => DescribeHook(attributed));
        // What a script's methods take that a scene may have called, for the values the scene gives them.
        var called = context.SyntaxProvider.ForAttributeWithMetadataName(ConnectionGenerator.ConnectableName, static (_, _) => true, static (attributed, _) => DescribeTypes(attributed));
        // What a script's fields hold, for a graph that reads and sets them.
        var held = context.SyntaxProvider.CreateSyntaxProvider(static (node, _) => node is ClassDeclarationSyntax { BaseList: not null }, static (declared, token) => DescribeFields(declared, token))
            .Where(static given => given != null);
        var compiled = context.CompilationProvider.Select(static (compilation, token) => (compilation.AssemblyName ?? "", BuiltAgainst(compilation, token)));
        context.RegisterSourceOutput(components.Collect().Combine(messages.Collect()).Combine(apis.Collect()).Combine(hooks.Collect()).Combine(called.Collect().Combine(held.Collect())).Combine(compiled),
            static (output, all) => Emit(output, [.. all.Left.Left.Left.Left.Left, .. all.Left.Left.Left.Left.Right, .. all.Left.Left.Left.Right, .. all.Left.Left.Right, .. all.Left.Right.Left, .. all.Left.Right.Right],
                                         all.Right.Item1, all.Right.Item2));
    }

    /// <summary>What writes one given: its entries, the types it has described, and what it leaves out.</summary>
    internal sealed class Describer
    {
        private readonly StringBuilder _entries = new(), _problems = new();
        private readonly Dictionary<string, int> _fieldCounts = [];

        public void Add(char kind, string owner, string name, string code, string extra, string stamp) =>
            _entries.Append(kind).Append(Separator).Append(owner).Append(Separator).Append(name).Append(Separator).Append(code).Append(Separator)
                    .Append(extra).Append(Separator).Append(stamp).Append(EntryEnd);

        public void LeaveOut(string member, string why) => _problems.Append(member).Append(Separator).Append(why).Append(EntryEnd);

        public Given Given(Location? where) => new(_entries.ToString(), _problems.ToString(), where);

        /// <summary>How many fields a record it described has.</summary>
        public int FieldsOf(string record) => _fieldCounts.TryGetValue(record, out var count) ? count : 0;

        /// <summary>The name the API gives a type: a C# number's own, text, a handle, or an enum's or a record's,
        /// described first, and a nullable result as its value, none given as the value's default; null, and why, for
        /// one no script holds.</summary>
        public string? NameOf(ITypeSymbol type, bool returned, out string why, int depth = 0)
        {
            why = "";
            if (returned && NullableOf(type) is { } value) return NameOf(value, true, out why, depth);
            if (type.SpecialType is >= SpecialType.System_Boolean and <= SpecialType.System_Double and not SpecialType.System_Decimal)
                return type.ToDisplayString();
            if (type.SpecialType == SpecialType.System_String) return "text";
            if (IsCharSpan(type))
            {
                if (!returned) return "text";
                why = "text is returned as a string";
                return null;
            }
            if (ListOf(type) is { } list)
            {
                // What is in it is described too, for whoever adds something to it.
                NameOf(((INamedTypeSymbol)type).TypeArguments[0], true, out _, depth);
                return list;
            }
            if (Implements(type, HandleName) || type.ToDisplayString() == EntityIdName) return "handle";
            if (type.ToDisplayString() == UuidName) return DescribeUuid();
            if (type is not INamedTypeSymbol named || !Visible(named) || named.IsGenericType || !named.IsUnmanagedType
                || named.TypeKind is not (TypeKind.Enum or TypeKind.Struct))
            {
                why = $"a script holds no {type.ToDisplayString()}";
                return null;
            }
            if (depth > MostDepth)
            {
                why = $"{FullName(type)} nests too deep";
                return null;
            }
            if (_fieldCounts.ContainsKey(FullName(named))) return FullName(named);
            return named.TypeKind == TypeKind.Enum ? DescribeEnum(named) : DescribeRecord(named, depth, out why);
        }

        /// <summary>A UUID, as a record of its two halves: what a script holds and hands on as it is, such as an
        /// entity's or an asset's.</summary>
        private string DescribeUuid()
        {
            const string Name = "Uuid";
            if (_fieldCounts.ContainsKey(Name)) return Name;
            _fieldCounts[Name] = 2;
            Add(TypeEntry, "", Name,
                $"new({Literal(Name)}, {Scripting}ApiTypeKind.Record, 16, 8) {{ Fields = [new(\"A\", \"ulong\", 0), new(\"B\", \"ulong\", 8)] }}",
                "", "record Uuid:A:ulong,B:ulong,");
            return Name;
        }

        private string DescribeEnum(INamedTypeSymbol type)
        {
            var target = TypeOf(type);
            var underlying = type.EnumUnderlyingType!;
            var members = new StringBuilder();
            var stamp = new StringBuilder("enum ").Append(FullName(type)).Append(':');
            foreach (var member in type.GetMembers().OfType<IFieldSymbol>().Where(field => field.HasConstantValue))
            {
                var value = underlying.SpecialType == SpecialType.System_UInt64 ? unchecked((long)Convert.ToUInt64(member.ConstantValue))
                    : Convert.ToInt64(member.ConstantValue);
                members.Append(members.Length == 0 ? "" : ", ").Append("new(").Append(Literal(member.Name)).Append(", ").Append(value).Append("L)");
                stamp.Append(member.Name).Append('=').Append(value).Append(',');
            }
            var isFlags = type.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == "System.FlagsAttribute");
            _fieldCounts[FullName(type)] = 0;
            Add(TypeEntry, "", FullName(type),
                $"new({Literal(FullName(type))}, {Scripting}ApiTypeKind.Enum, {Unsafe}.SizeOf<{target}>(), {Unsafe}.SizeOf<{target}>()) "
                + $"{{ Underlying = {Literal(underlying.ToDisplayString())}, Members = [{members}], IsFlags = {(isFlags ? "true" : "false")} }}",
                "", stamp.ToString());
            return FullName(type);
        }

        /// <summary>A struct as a record of its fields. One the API marks (a component, a message, a [ScriptApi] struct)
        /// leaves out a field no script holds; any other is a record only when it is plain data: all its fields public
        /// and held, as System.Numerics' vectors.</summary>
        private string? DescribeRecord(INamedTypeSymbol type, int depth, out string why)
        {
            why = "";
            var marked = AttributeOf(type, ComponentName) != null || AttributeOf(type, MessageName) != null || AttributeOf(type, ScriptApiName) != null;
            var target = TypeOf(type);
            var fields = new StringBuilder();
            var accessors = new StringBuilder();
            var stamp = new StringBuilder("record ").Append(FullName(type)).Append(':');
            var count = 0;
            foreach (var field in Fields(type))
            {
                var name = SceneGenerator.NameOf(field);
                // An auto-property's field, which a type read from metadata does not link to its property.
                var isPublic = field.DeclaredAccessibility == Accessibility.Public
                    || type.GetMembers(name).Any(property => property is IPropertySymbol { DeclaredAccessibility: Accessibility.Public, IsStatic: false }
                                                             && field.Name != name);
                var fieldType = isPublic ? NameOf(field.Type, false, out why, depth + 1) : null;
                if (!isPublic) why = $"{FullName(type)} keeps {name} its own";
                if (fieldType == null)
                {
                    if (!marked) return null;
                    if (isPublic) LeaveOut($"{FullName(type)}.{name}", why);
                    continue;
                }
                // An accessor is made as the program runs, which takes much longer than naming the field.
                var isNamed = field is { AssociatedSymbol: null, IsReadOnly: false, DeclaredAccessibility: Accessibility.Public };
                var accessor = $"{Placeholder}_{count}";
                fields.Append(count == 0 ? "" : ", ").Append("new(").Append(Literal(name)).Append(", ").Append(Literal(fieldType))
                      .Append($", {Call}OffsetOf(ref value, ref {(isNamed ? $"value.@{field.Name}" : $"{accessor}(ref value)")}))").Append(SaidOfField(type, field, name));
                if (!isNamed)
                    accessors.Append("    [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = ")
                             .Append(Literal(field.Name)).Append(")] private static extern ref ").Append(TypeOf(field.Type)).Append(' ').Append(accessor)
                             .Append("(ref ").Append(target).AppendLine(" value);");
                stamp.Append(name).Append(':').Append(fieldType).Append(',');
                count++;
            }
            why = "";
            _fieldCounts[FullName(type)] = count;
            var made = $"new({Literal(FullName(type))}, {Scripting}ApiTypeKind.Record, {Unsafe}.SizeOf<{target}>(), {Call}AlignmentOf<{target}>()";
            Add(TypeEntry, "", FullName(type), count == 0 ? $"{made})" : $"{made}, {Placeholder})",
                count == 0 ? "" : $"    private static {Scripting}ApiField[] {Placeholder}()\n    {{\n        var value = default({target});\n        return [{fields}];\n    }}\n{accessors}",
                stamp.ToString());
            return FullName(type);
        }

        /// <summary>What is said of a record's field beside its type: the code behind it, or nothing.</summary>
        private static string SaidOfField(INamedTypeSymbol type, IFieldSymbol field, string name)
        {
            ISymbol said = type.GetMembers(name).FirstOrDefault(member => member is IPropertySymbol) ?? field;
            // What is in a value may always be set with the whole of it; what a component keeps to itself may not.
            var isComponent = AttributeOf(type, ComponentName) != null;
            var isReadOnly = isComponent && (field.IsReadOnly || AttributeOf(said, ResultName) != null || Says(said, ReadOnlyName, true));
            return Initializer(KindCode(field.Type), EndingsCode(said), isReadOnly ? "ReadOnly = true" : null, isComponent && Says(said, BrowsableName, false) ? "Hidden = true" : null,
                               FormerNames.Of(said) is { Count: > 0 } former ? $"Former = {Literal(string.Join(",", former))}" : null);
        }

        /// <summary>Whether a mark that takes yes or no is on a member and says <paramref name="what"/>.</summary>
        private static bool Says(ISymbol member, string mark, bool what) =>
            AttributeOf(member, mark) is { ConstructorArguments.Length: 1 } said && said.ConstructorArguments[0].Value is bool value && value == what;

        /// <summary>A member of <paramref name="type"/>: a function, or a method of <paramref name="owner"/>'s class
        /// called on <paramref name="self"/>, what the handle names, or the one in use. A field is read as a property
        /// is, as <paramref name="fields"/> lets it.</summary>
        public void Member(INamedTypeSymbol type, ISymbol member, string? owner, string? self, FieldAccess fields)
        {
            var named = AttributeOf(type, ScriptApiName)?.NamedArguments.FirstOrDefault(argument => argument.Key == "Name").Value.Value as string;
            var where = $"{named ?? FullName(type)}.{member.Name}";
            if (member.DeclaredAccessibility != Accessibility.Public || member.IsImplicitlyDeclared || member.IsOverride
                || member is IFieldSymbol described && (described.IsConst || fields == FieldAccess.None) || ImplementsInterface(type, member)) return;
            string name, target, of;
            var first = 0;
            var why = "";
            if (member.IsStatic)
            {
                (of, name, target) = ("", where, TypeOf(type));
            }
            else if (self == null)
            {
                if (member is IMethodSymbol { MethodKind: MethodKind.Ordinary } or IPropertySymbol or IFieldSymbol)
                    LeaveOut(where, $"an instance member of {FullName(type)}, which a script holds no handle of nor has one in use of");
                return;
            }
            else
            {
                first = owner == null ? 0 : 1;
                (of, name, target) = owner == null ? ("", where, self) : (owner, member.Name, self);
            }

            switch (member)
            {
                case IMethodSymbol { MethodKind: MethodKind.Ordinary } method:
                {
                    if (method.IsGenericMethod)
                    {
                        LeaveOut(where, "it is generic");
                        return;
                    }
                    var parameters = new List<Parameter>();
                    var arguments = new List<string>();
                    foreach (var parameter in method.Parameters)
                    {
                        var byReference = parameter.RefKind is RefKind.Ref or RefKind.Out;
                        var parameterType = byReference ? null : NameOf(parameter.Type, false, out why);
                        if (parameterType == null)
                        {
                            LeaveOut(where, byReference ? $"it takes {parameter.Name} by reference" : $"{parameter.Name}: {why}");
                            return;
                        }
                        arguments.Add(Argument(parameter.Type, first + parameters.Count));
                        parameters.Add(new(parameter.Name, parameterType, DefaultOf(parameter), SaidOf(parameter)));
                    }
                    if (GivenBy(method, $"{target}.{method.Name}({string.Join(", ", arguments)})", out why) is not { } gives)
                    {
                        LeaveOut(where, why);
                        return;
                    }
                    Function(of, name, method, parameters, gives, AttributeOf(method, PureName) != null);
                    break;
                }
                case IPropertySymbol { IsIndexer: true }:
                    LeaveOut(where, "an indexer");
                    break;
                case IFieldSymbol field:
                {
                    var valueType = NameOf(field.Type, true, out why);
                    if (valueType == null)
                    {
                        LeaveOut(where, why);
                        return;
                    }
                    Function(of, name, field, [], new(Stored(field.Type, $"{target}.{field.Name}"), valueType, KindCode(field.Type)), pure: true);
                    if (!field.IsReadOnly && (field.IsStatic || fields == FieldAccess.ReadWrite)) Setter(of, name, field, valueType, $"{target}.{field.Name}", field.Type, first);
                    break;
                }
                case IPropertySymbol property:
                {
                    var valueType = NameOf(property.Type, property.GetMethod != null, out why);
                    if (valueType == null)
                    {
                        LeaveOut(where, why);
                        return;
                    }
                    if (property.GetMethod is { DeclaredAccessibility: Accessibility.Public })
                        Function(of, name, property, [], new(Stored(property.Type, $"{target}.{property.Name}"), valueType, KindCode(property.Type)), pure: true);
                    if (property.SetMethod is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false })
                        Setter(of, name, property, valueType, $"{target}.{property.Name}", property.Type, first);
                    break;
                }
            }
        }

        /// <summary>What sets a property or a field: <c>SetName</c>, taking its value.</summary>
        private void Setter(string of, string name, ISymbol member, string valueType, string place, ITypeSymbol type, int first)
        {
            var dot = name.LastIndexOf('.') + 1;
            Function(of, name.Substring(0, dot) + SetterStart + name.Substring(dot), member, [new("value", valueType, null, Initializer(KindCode(type), EndingsCode(member)))],
                     new($"{place} = {Argument(type, first)};", null, null), pure: false, isSetter: true);
        }

        /// <summary>What a method gives, called by <paramref name="call"/>: null, and why, where no script holds it. A task's is what it
        /// gives in the end, for which the caller waits.</summary>
        public Gives? GivenBy(IMethodSymbol method, string call, out string why)
        {
            why = "";
            if (method.ReturnsVoid) return new(call + ";", null, null);
            if (method.ReturnsByRef || method.ReturnsByRefReadonly)
            {
                why = "it returns a reference";
                return null;
            }
            var (type, definition) = (method.ReturnType, method.ReturnType.OriginalDefinition.ToDisplayString());
            var begin = $"using var context = {Timed}Enter(); {Timed}Give({call}";
            if (Tasks.Contains(definition) || definition == ScriptWaitName) return new(begin + ");", null, null, TakesTime: true);
            var isTask = TasksOf.Contains(definition);
            if (isTask) type = ((INamedTypeSymbol)type).TypeArguments[0];
            if (NameOf(type, true, out why) is { } name)
                return isTask ? new($"{begin}, result, static (given, into) => {{ {Stored(type, "given", "into")} }});", name, KindCode(type), TakesTime: true) : new(Stored(type, call), name, KindCode(type));
            why = $"its result: {why}";
            return null;
        }

        /// <summary>A method the engine calls in a script, which takes what a script is given.</summary>
        public void Hook(IMethodSymbol hook)
        {
            // Named by the attribute when it only describes the C# hook of that name to scripts of other languages.
            var name = AttributeOf(hook, HookName)?.NamedArguments.FirstOrDefault(argument => argument.Key == "Name").Value.Value as string ?? hook.Name;
            var parameters = new List<string>();
            var stamp = new StringBuilder("hook ").Append(name).Append('(');
            var why = "";
            foreach (var parameter in hook.Parameters)
            {
                var type = NameOf(parameter.Type, false, out why);
                if (type == null)
                {
                    LeaveOut($"{hook.ContainingType.Name}.{name}", $"{parameter.Name}: {why}");
                    return;
                }
                parameters.Add($"new({Literal(parameter.Name)}, {Literal(type)}){SaidOf(parameter)}");
                stamp.Append(type).Append(',');
            }
            var result = hook.ReturnsVoid ? null : NameOf(hook.ReturnType, true, out why);
            if (!hook.ReturnsVoid && result == null)
            {
                LeaveOut($"{hook.ContainingType.Name}.{name}", $"its result: {why}");
                return;
            }
            Add(HookEntry, "", name,
                $"new({Literal(name)}, {DocLiteral(hook)}, [{string.Join(", ", parameters)}]{(result == null ? "" : ", " + Literal(result))}){Initializer(NodeCode(hook))}", "",
                stamp.Append(')').Append(result).ToString());
        }

        private void Function(string owner, string name, ISymbol member, List<Parameter> parameters, Gives gives, bool pure, bool isSetter = false)
        {
            var listed = string.Join(", ", parameters.Select(parameter =>
                $"new({Literal(parameter.Name)}, {Literal(parameter.Type)}{(parameter.Default == null ? "" : ", " + parameter.Default)}){parameter.Said}"));
            var former = FormerNames.Of(member).Select(before => isSetter ? SetterStart + before : before).ToList();
            // A function is named with its class; a method's class has former names of its own.
            if (owner.Length == 0)
            {
                var (its, own) = (name.Substring(0, name.LastIndexOf('.')), name.Substring(name.LastIndexOf('.') + 1));
                former = [.. FormerNames.Of(member.ContainingType).Prepend(its).SelectMany(of => former.Prepend(own).Select(each => $"{of}.{each}")).Skip(1)];
            }
            Add(FunctionEntry, owner, name,
                $"new({Literal(name)}, {DocLiteral(member)}, [{listed}], {(gives.Result == null ? "null" : Literal(gives.Result))}, {Placeholder}, {(pure ? "true" : "false")})"
                + gives.Said(NodeCode(member, member.ContainingType, isSetter), former),
                $"    private static void {Placeholder}({Scripting}ApiArgs args, {Scripting}ApiResult result) {{ {gives.Body} }}\n",
                $"{owner}.{name}({string.Join(",", parameters.Select(parameter => parameter.Type + (parameter.Default == null ? "" : "=" + parameter.Default)))}){gives.Result}{(pure ? " pure" : "")}{(gives.TakesTime ? " takes time" : "")}");
        }
    }

    /// <summary>A parameter: <paramref name="Said"/> is the code behind it that says what it is beside its type.</summary>
    private sealed record Parameter(string Name, string Type, string? Default, string Said);

    /// <summary>What a call gives: the statements that call it and put its result where it goes, the result's type, and the code that says what a
    /// handle it gives is of.</summary>
    internal sealed record Gives(string Body, string? Result, string? Kind, bool TakesTime = false)
    {
        /// <summary>The code behind a function that gives this.</summary>
        public string Said(string? node, IReadOnlyCollection<string> former) =>
            Initializer(Kind == null ? null : "Result" + Kind, TakesTime ? "TakesTime = true" : null, node, former.Count == 0 ? null : $"Former = [{string.Join(", ", former.Select(Literal))}]");
    }

    /// <summary>What is said of a parameter behind its name and its type.</summary>
    internal static string SaidOf(IParameterSymbol parameter) =>
        Initializer(KindCode(parameter.Type), EndingsCode(parameter), AttributeOf(parameter, NodeName) is { ConstructorArguments.Length: > 0 } mark ? $"Title = {Literal(mark.ConstructorArguments[0].Value as string ?? "")}" : null,
                    parameter is { Ordinal: 0, ContainingSymbol: IMethodSymbol { IsExtensionMethod: true } } && parameter.Type.ToDisplayString() == EntityName ? "IsOwn = true" : null);

    /// <summary>What is said of a script's method that a scene and a graph may call. The script says its group as the game runs, for one that derives from it too.</summary>
    internal static string SaidOf(IMethodSymbol method, Gives gives) => gives.Said(NodeCode(method), FormerNames.Of(method));

    /// <summary>What is said of a thing behind the call that makes it: <c> { Kind = "...", Node = ... }</c>, or nothing.</summary>
    internal static string Initializer(params string?[] said) => string.Join(", ", said.Where(each => each != null)) is { Length: > 0 } all ? $" {{ {all} }}" : "";

    /// <summary>The name of a list by what is in it, as the graphs' plugin defines it; null for no list and for one of anything else.</summary>
    private static string? ListOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "ScriptList", TypeArguments.Length: 1 } list && type.ContainingNamespace.ToDisplayString() == "Fluxion.Core.Scripting"
        && list.TypeArguments[0] is INamedTypeSymbol item && ListSorts.Names.TryGetValue(SceneGenerator.FullName(item), out var name) ? name : null;

    /// <summary>The C# type of a list's items, or null for a type that is no list.</summary>
    internal static string? ItemOfList(string list) => ListSorts.Names.FirstOrDefault(known => known.Value == list).Key is { } item ? "global::" + item : null;

    /// <summary>What a handle is of, where it is no entity's: a resource, by its full name, or a class of the API.</summary>
    internal static string? KindCode(ITypeSymbol type)
    {
        if (!Implements(type, HandleName) || type.ToDisplayString() == EntityName || ListOf(type) != null) return null;
        return $"Kind = {Literal(type is INamedTypeSymbol { TypeArguments.Length: 1 } resource ? resource.TypeArguments[0].ToDisplayString() : FullName(type))}";
    }

    private static string? EndingsCode(ISymbol said) =>
        AttributeOf(said, FilterName) is { ConstructorArguments.Length: 1 } filter && filter.ConstructorArguments[0] is { Kind: TypedConstantKind.Array, IsNull: false } endings
            ? $"Endings = {Literal(string.Join(",", endings.Values.Select(ending => ending.Value as string)))}" : null;

    /// <summary>How a graph shows a member: what its own mark says, and that of the type it is in for a group and an icon it does not say.</summary>
    internal static string? NodeCode(ISymbol member, ISymbol? owner = null, bool isSetter = false)
    {
        var (own, owners) = (AttributeOf(member, NodeName), owner == null ? null : AttributeOf(owner, NodeName));
        if (own == null && owners == null) return null;
        static string Said(AttributeData? mark, int argument) => mark != null && mark.ConstructorArguments.Length > argument ? mark.ConstructorArguments[argument].Value as string ?? "" : "";
        static object? Named(AttributeData? mark, string name) => mark?.NamedArguments.FirstOrDefault(argument => argument.Key == name).Value.Value;
        static string Either(string one, string other) => one.Length > 0 ? one : other;
        var title = Said(own, 0);
        if (isSetter && title.Length > 0) title = $"Set {char.ToLowerInvariant(title[0])}{title.Substring(1)}";
        var (group, icon, words) = (Either(Said(own, 1), Said(owners, 1)), Either(Named(own, "Icon") as string ?? "", Named(owners, "Icon") as string ?? ""), Named(own, "Words") as string ?? "");
        return $"Node = new({Literal(title)}, {Literal(group)}){Initializer(icon.Length > 0 ? $"Icon = {Literal(icon)}" : null, words.Length > 0 ? $"Words = {Literal(words)}" : null, Named(own, "IsCommon") is true ? "IsCommon = true" : null)}";
    }

    /// <summary>The argument at <paramref name="index"/> of <c>args</c>.</summary>
    internal static string Argument(ITypeSymbol type, int index) =>
        type.SpecialType == SpecialType.System_String ? $"args.Text({index})"
        : IsCharSpan(type) ? $"args.Chars({index})"
        : Implements(type, HandleName) ? $"{Call}FromHandle<{TypeOf(type)}>(args.At<ulong>({index}))"
        : $"args.At<{TypeOf(type)}>({index})";

    /// <summary>The value a nullable value type holds, or null for any other type.</summary>
    private static ITypeSymbol? NullableOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : null;

    /// <summary>A call's statement, its result stored in <paramref name="into"/>: a nullable one's none as its value's default.</summary>
    private static string Stored(ITypeSymbol type, string call, string into = "result") =>
        NullableOf(type) is { } value ? Stored(value, $"({call}).GetValueOrDefault()", into)
        : type.SpecialType == SpecialType.System_String ? $"{into}.SetText({call});"
        : Implements(type, HandleName) ? $"{into}.Set({Call}HandleOf({call}));"
        : $"{into}.Set<{TypeOf(type)}>({call});";

    /// <summary>A parameter's default as a typed constant, when it is a bool or a finite number, or an enum's member as its
    /// integer: what the API describes a script may leave out.</summary>
    internal static string? DefaultOf(IParameterSymbol parameter)
    {
        if (!parameter.HasExplicitDefaultValue || parameter.ExplicitDefaultValue is not { } value) return null;
        var type = parameter.Type is INamedTypeSymbol { TypeKind: TypeKind.Enum, EnumUnderlyingType: { } underlying } ? underlying : parameter.Type;
        if (type.SpecialType is not (SpecialType.System_Boolean or SpecialType.System_SByte or SpecialType.System_Byte or SpecialType.System_Int16
            or SpecialType.System_UInt16 or SpecialType.System_Int32 or SpecialType.System_UInt32 or SpecialType.System_Int64 or SpecialType.System_UInt64
            or SpecialType.System_Single or SpecialType.System_Double)) return null;
        if (value is float single && (float.IsNaN(single) || float.IsInfinity(single)) || value is double number && (double.IsNaN(number) || double.IsInfinity(number)))
            return null;
        return $"({type.ToDisplayString()})({SymbolDisplay.FormatPrimitive(value, quoteStrings: false, useHexadecimalNumbers: false)})";
    }

    private static bool IsCharSpan(ITypeSymbol type) =>
        type is INamedTypeSymbol { TypeArguments.Length: 1 } span && span.TypeArguments[0].SpecialType == SpecialType.System_Char
        && span.OriginalDefinition.ToDisplayString() == "System.ReadOnlySpan<T>";

    /// <summary>Whether a type implements the generic interface <paramref name="name"/>.</summary>
    private static bool Implements(ITypeSymbol type, string name) =>
        type.AllInterfaces.Any(contract => contract.OriginalDefinition.ToDisplayString() == name);

    /// <summary>Whether a member is the implementation of an interface's: Equals of IEquatable, a handle's own.</summary>
    private static bool ImplementsInterface(INamedTypeSymbol type, ISymbol member) =>
        type.AllInterfaces.SelectMany(contract => contract.GetMembers())
            .Any(required => SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(required), member));

    /// <summary>A type as the API names it: after what it is in, as a message after its component, <c>Timer.Timeout</c>.</summary>
    private static string FullName(ITypeSymbol type) => type.ContainingType is { } outer ? $"{FullName(outer)}.{type.Name}" : type.Name;

    /// <summary>Whether code outside the assembly can name it.</summary>
    internal static bool Visible(INamedTypeSymbol type)
    {
        for (var outer = type; outer != null; outer = outer.ContainingType)
            if (outer.DeclaredAccessibility != Accessibility.Public) return false;
        return true;
    }

    private static string? ComponentNameOf(INamedTypeSymbol type) =>
        AttributeOf(type, ComponentName) is { } component
            ? component.NamedArguments.FirstOrDefault(argument => argument.Key == "Name").Value.Value as string ?? type.Name
            : null;

    private static Given? DescribeApi(GeneratorAttributeSyntaxContext attributed)
    {
        var symbol = attributed.TargetSymbol;
        if ((symbol as INamedTypeSymbol ?? symbol.ContainingType) is not { } type) return null;
        var describer = new Describer();
        var where = symbol.Locations.FirstOrDefault();
        if (!Visible(type) || type.IsGenericType)
        {
            describer.LeaveOut(FullName(type), "a generic or hidden type");
            return describer.Given(where);
        }
        // What an instance member is called on: what the handle names, the one in use, or a component on the handle's
        // entity.
        string? owner = null, self = null;
        var target = TypeOf(type);
        if (Implements(type, HandleName))
        {
            (owner, self) = (FullName(type), $"{Call}FromHandle<{target}>(args.At<ulong>(0))");
            describer.Add(ClassEntry, "", owner, $"{DocLiteral(type)}, null{ClassEnd}{SaidOf(type)}", "", $"class {owner}");
        }
        else if (Implements(type, CurrentName)) self = $"{Call}Current<{target}>()";
        else if (ComponentNameOf(type) is { } component)
        {
            var record = describer.NameOf(type, false, out _);
            (owner, self) = (component, $"{Call}ComponentOf<{target}>(args.At<ulong>(0))");
            describer.Add(ClassEntry, "", owner, $"{DocLiteral(type)}, {Literal(record!)}{ClassEnd}{SaidOf(type)}", "", $"class {owner}:{record}");
        }
        // A component's fields are its record's; a handle that is a value is a copy, which a script reads only.
        var fields = ComponentNameOf(type) != null ? FieldAccess.None
            : type.IsValueType && Implements(type, HandleName) ? FieldAccess.Read : FieldAccess.ReadWrite;
        foreach (var member in symbol is INamedTypeSymbol ? type.GetMembers() : [symbol]) describer.Member(type, member, owner, self, fields);
        return describer.Given(where);
    }

    /// <summary>How a graph shows a class, a component or a message, and the names it had, as the code behind it.</summary>
    private static string SaidOf(INamedTypeSymbol type) =>
        new Gives("", null, null).Said(NodeCode(type, type.ContainingType), [.. FormerNames.Of(type).Select(name => type.ContainingType is { } outer && !name.Contains('.') ? $"{FullName(outer)}.{name}" : name)]);

    private static Given? DescribeStruct(GeneratorAttributeSyntaxContext attributed, bool isComponent)
    {
        if (attributed.TargetSymbol is not INamedTypeSymbol type) return null;
        var describer = new Describer();
        var where = type.Locations.FirstOrDefault();
        var record = describer.NameOf(type, false, out var why);
        if (record == null)
        {
            describer.LeaveOut(FullName(type), why);
            return describer.Given(where);
        }
        if (isComponent)
        {
            var name = ComponentNameOf(type)!;
            var target = TypeOf(type);
            describer.Add(ComponentEntry, "", name, $"new {Scripting}ApiComponent<{target}>({Literal(name)}, {DocLiteral(type)}, {Literal(record)}){SaidOf(type)}", "",
                $"component {name}:{record}");
        }
        else
        {
            var payload = describer.FieldsOf(record) == 0 ? null : record;
            var heard = type.IsUnmanagedType ? $"<{TypeOf(type)}>" : "";
            describer.Add(EventEntry, "", FullName(type), $"new {Scripting}ApiEvent{heard}({Literal(FullName(type))}, {DocLiteral(type)}, {(payload == null ? "null" : Literal(payload))}){SaidOf(type)}", "",
                          $"event {FullName(type)}:{payload}");
        }
        return describer.Given(where);
    }

    /// <summary>The enums and records a method takes. What no scene can give is said by <see cref="ConnectionGenerator"/>.</summary>
    private static Given? DescribeTypes(GeneratorAttributeSyntaxContext attributed)
    {
        if (attributed.TargetSymbol is not IMethodSymbol method) return null;
        var describer = new Describer();
        foreach (var parameter in method.Parameters) describer.NameOf(parameter.Type, returned: false, out _);
        return describer.Given(null);
    }

    /// <summary>The enums and records that a script's public fields and properties hold.</summary>
    private static Given? DescribeFields(GeneratorSyntaxContext declared, CancellationToken token)
    {
        if (declared.SemanticModel.GetDeclaredSymbol(declared.Node, token) is not INamedTypeSymbol type || !ConnectionGenerator.IsScript(type)) return null;
        var describer = new Describer();
        foreach (var member in type.GetMembers())
        {
            if (member.IsStatic || member.DeclaredAccessibility != Accessibility.Public) continue;
            var held = member switch { IFieldSymbol field => field.Type, IPropertySymbol property => property.Type, _ => null };
            if (held is { IsValueType: true, SpecialType: SpecialType.None }) describer.NameOf(held, returned: false, out _);
        }
        return describer.Given(null) is { Entries.Length: > 0 } given ? given : null;
    }

    private static Given? DescribeHook(GeneratorAttributeSyntaxContext attributed)
    {
        if (attributed.TargetSymbol is not IMethodSymbol hook) return null;
        var describer = new Describer();
        describer.Hook(hook);
        return describer.Given(hook.Locations.FirstOrDefault());
    }

    /// <summary>The stamps of the assemblies it is built against, each its name and stamp.</summary>
    private static string BuiltAgainst(Compilation compilation, CancellationToken token)
    {
        var against = new StringBuilder();
        foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            token.ThrowIfCancellationRequested();
            foreach (var attribute in assembly.GetAttributes())
                if (attribute.AttributeClass?.ToDisplayString() == StampName && attribute.ConstructorArguments.Length == 1)
                    against.Append(assembly.Identity.Name).Append(Separator).Append(attribute.ConstructorArguments[0].Value).Append(EntryEnd);
        }
        return against.ToString();
    }

    private static void Emit(SourceProductionContext output, Given?[] everything, string assemblyName, string builtAgainst)
    {
        var lists = new Dictionary<char, StringBuilder> { [TypeEntry] = new(), [FunctionEntry] = new(), [ComponentEntry] = new(), [EventEntry] = new(), [HookEntry] = new() };
        var classes = new List<(string Name, string Header, string Said, StringBuilder Methods)>();
        var taken = new Dictionary<string, string>();
        var extra = new StringBuilder();
        var stamped = new StringBuilder();
        var number = 0;
        foreach (var given in everything)
        {
            if (given == null) continue;
            foreach (var problem in given.Problems.Split([EntryEnd], StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = problem.Split(Separator);
                output.ReportDiagnostic(Diagnostic.Create(LeftOut, given.Where, parts[0], parts[1]));
            }
            foreach (var entry in given.Entries.Split([EntryEnd], StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = entry.Split(Separator);
                var (kind, owner, name, code) = (parts[0][0], parts[1], parts[2], parts[3]);
                // The same thing given twice is one; another thing of a name taken is left out.
                var key = $"{kind}{owner}.{name}";
                if (taken.TryGetValue(key, out var before))
                {
                    if (before != code + parts[5]) output.ReportDiagnostic(Diagnostic.Create(LeftOut, given.Where, name, "another of its name is in the API already"));
                    continue;
                }
                taken[key] = code + parts[5];
                var id = $"Api{number++}";
                code = code.Replace(Placeholder, id);
                extra.Append(parts[4].Replace(Placeholder, id));
                stamped.Append(parts[5]).Append('\n');
                if (kind == ClassEntry) classes.Add((name, code.Split(ClassEnd)[0], code.Split(ClassEnd)[1], new StringBuilder()));
                else if (kind == FunctionEntry && owner.Length > 0)
                {
                    var index = classes.FindIndex(known => known.Name == owner);
                    if (index < 0)
                    {
                        classes.Add((owner, "null, null", "", new StringBuilder()));
                        index = classes.Count - 1;
                    }
                    classes[index].Methods.Append(classes[index].Methods.Length == 0 ? "" : ",\n                ").Append(code);
                }
                else lists[kind].Append("            ").Append(code).AppendLine(",");
            }
        }

        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/> by Fluxion.Core.Generators: this assembly's part of the scripting API.");
        var against = builtAgainst.Split([EntryEnd], StringSplitOptions.RemoveEmptyEntries);
        foreach (var assembly in against)
        {
            var parts = assembly.Split(Separator);
            source.Append("[assembly: ").Append(Scripting).Append("BuiltAgainst(").Append(Literal(parts[0])).Append(", ").Append(parts[1]).AppendLine("UL)]");
        }
        if (number == 0)
        {
            if (against.Length > 0) output.AddSource("ScriptApi.g.cs", source.ToString());
            return;
        }
        var stamp = HashStart;
        foreach (var letter in stamped.ToString()) stamp = unchecked((stamp ^ letter) * HashPrime);
        source.Append("[assembly: ").Append(Scripting).Append("ScriptApiStamp(").Append(stamp).AppendLine("UL)]");
        source.AppendLine("namespace Fluxion.Core.Generated;");
        source.AppendLine("file static class ScriptApiRegistration");
        source.AppendLine("{");
        source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        var classList = new StringBuilder();
        foreach (var (name, header, said, methods) in classes)
            classList.Append("            new(").Append(Literal(name)).Append(", ").Append(header).Append(",\n            [\n                ").Append(methods)
                     .Append("\n            ])").Append(said).AppendLine(",");
        (string Name, string Type, StringBuilder Items)[] all =
        [
            ("Types", "ApiType", lists[TypeEntry]), ("Functions", "ApiFunction", lists[FunctionEntry]), ("Classes", "ApiClass", classList),
            ("Components", "ApiComponent", lists[ComponentEntry]), ("Events", "ApiEvent", lists[EventEntry]), ("Hooks", "ApiHook", lists[HookEntry]),
        ];
        source.Append("    internal static void Register() => ").Append(Scripting).Append("ScriptApiParts.Add(new(").Append(Literal(assemblyName)).Append(", ").Append(stamp).Append("UL");
        foreach (var (name, _, items) in all) source.Append(", ").Append(items.Length == 0 ? "null" : name);
        source.AppendLine("));");
        foreach (var (name, type, items) in all)
            if (items.Length > 0) source.Append("\n    private static ").Append(Scripting).Append(type).Append("[] ").Append(name).Append("() =>\n        [\n").Append(items).AppendLine("        ];");
        source.AppendLine();
        source.Append(extra);
        source.AppendLine("}");
        output.AddSource("ScriptApi.g.cs", source.ToString());
    }

    /// <summary>The code of a field's <c>FieldHints</c>: the summary of its doc, and every hint on it made as written (an
    /// attribute derived from FieldHintAttribute, or one of .NET's designer attributes); null for neither.</summary>
    /// <param name="withNode">With how a graph shows it too: of a script, whose class in the API is made of its hints.</param>
    internal static string? HintsOf(ISymbol member, bool withNode = false)
    {
        var hints = new StringBuilder();
        foreach (var attribute in member.GetAttributes())
            if (attribute.AttributeClass is { } type && (IsHint(type) || withNode && type.ToDisplayString() == NodeName) && Made(attribute) is { } made) hints.Append(", ").Append(made);
        var doc = DocOf(member);
        return doc == null && hints.Length == 0 ? null : $"new {Scripting}FieldHints({(doc == null ? "null" : Literal(doc))}{hints})";
    }

    private static bool IsHint(INamedTypeSymbol type)
    {
        if (type.ContainingNamespace?.ToDisplayString() == DesignerNamespace || type.ToDisplayString() == FormerNames.AttributeName) return true;
        for (var level = type.BaseType; level != null; level = level.BaseType)
            if (level.ToDisplayString() == FieldHintName) return true;
        return false;
    }

    /// <summary>An attribute made as it is written: its constructor's arguments, then its named ones.</summary>
    private static string? Made(AttributeData attribute)
    {
        var arguments = attribute.ConstructorArguments.Select(Constant).ToList();
        var named = attribute.NamedArguments.Select(argument => Constant(argument.Value) is { } value ? $"{argument.Key} = {value}" : null).ToList();
        if (arguments.Contains(null) || named.Contains(null)) return null;
        return $"new {TypeOf(attribute.AttributeClass!)}({string.Join(", ", arguments)}){(named.Count == 0 ? "" : $" {{ {string.Join(", ", named)} }}")}";
    }

    /// <summary>An attribute's argument as C#: a number, text, an enum's value, a type or an array of them.</summary>
    private static string? Constant(TypedConstant constant)
    {
        if (constant.IsNull) return "null";
        switch (constant.Kind)
        {
            case TypedConstantKind.Array:
                var items = constant.Values.Select(Constant).ToList();
                return items.Contains(null) ? null : $"new {TypeOf(constant.Type!)} {{ {string.Join(", ", items)} }}";
            case TypedConstantKind.Type:
                return $"typeof({TypeOf((ITypeSymbol)constant.Value!)})";
            case TypedConstantKind.Enum:
                return $"({TypeOf(constant.Type!)})({Convert.ToString(constant.Value, CultureInfo.InvariantCulture)})";
            case TypedConstantKind.Primitive:
                return constant.Value switch
                {
                    string text => Literal(text),
                    bool truth => truth ? "true" : "false",
                    char letter => $"(char){(int)letter}",
                    double number => double.IsNaN(number) || double.IsInfinity(number) ? $"double.{(double.IsNaN(number) ? "NaN" : number > 0 ? "PositiveInfinity" : "NegativeInfinity")}"
                        : number.ToString("R", CultureInfo.InvariantCulture) + "d",
                    float number => float.IsNaN(number) || float.IsInfinity(number) ? $"float.{(float.IsNaN(number) ? "NaN" : number > 0 ? "PositiveInfinity" : "NegativeInfinity")}"
                        : number.ToString("R", CultureInfo.InvariantCulture) + "f",
                    { } number => $"({TypeOf(constant.Type!)})({Convert.ToString(number, CultureInfo.InvariantCulture)})",
                    null => "null",
                };
            default:
                return null;
        }
    }

    /// <summary>The summary of a member's doc comment as one line of text, a literal, or null.</summary>
    internal static string DocLiteral(ISymbol symbol) => DocOf(symbol) is { Length: > 0 } doc ? Literal(doc) : "null";

    /// <summary>The summary of a member's doc comment as one line of plain text: a reference as its name, code left
    /// out. Read from the comment itself when the compiler was not asked for the documentation.</summary>
    internal static string? DocOf(ISymbol symbol)
    {
        var xml = symbol.GetDocumentationCommentXml();
        if (string.IsNullOrEmpty(xml))
        {
            var lines = new StringBuilder();
            foreach (var reference in symbol.DeclaringSyntaxReferences)
            {
                var declared = reference.GetSyntax();
                if (declared is VariableDeclaratorSyntax { Parent.Parent: { } field }) declared = field;
                foreach (var trivia in declared.GetLeadingTrivia())
                {
                    if (!trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)
                        && !(trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) && trivia.ToString().StartsWith("///"))) continue;
                    foreach (var line in trivia.ToFullString().Split('\n'))
                    {
                        var text = line.Trim();
                        lines.Append(text.StartsWith("///") ? text.Substring(3) : text).Append(' ');
                    }
                }
            }
            if (lines.Length == 0) return null;
            xml = "<doc>" + lines + "</doc>";
        }
        try
        {
            var summary = XDocument.Parse(xml).Descendants("summary").FirstOrDefault();
            if (summary == null) return null;
            var text = new StringBuilder();
            TextOf(summary, text);
            return string.Join(" ", text.ToString().Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static void TextOf(XElement element, StringBuilder text)
    {
        foreach (var node in element.Nodes())
        {
            if (node is XText plain) text.Append(plain.Value);
            else if (node is XElement { Name.LocalName: "code" }) continue;
            else if (node is XElement inner && !inner.Nodes().Any()
                     && ((string?)inner.Attribute("cref") ?? (string?)inner.Attribute("langword") ?? (string?)inner.Attribute("name")) is { } named)
            {
                // "T:Fluxion.Core.Time.Timer", "Get{T}", "Unsafe.IsNullRef{T}(ref readonly T)": its last name.
                var cut = named.IndexOfAny(['(', '{', '`']);
                if (cut >= 0) named = named.Substring(0, cut);
                text.Append(named.Substring(Math.Max(named.LastIndexOf('.'), named.IndexOf(':')) + 1));
            }
            else if (node is XElement nested) TextOf(nested, text);
        }
    }
}

/// <summary>What a type of the API lets a script do with its public fields.</summary>
internal enum FieldAccess { None, Read, ReadWrite }
