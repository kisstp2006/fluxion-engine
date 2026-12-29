// SPDX-License-Identifier: MIT OR Apache-2.0
// What a scene's connections may use of a script: the methods marked [Connectable], which the script's table lists
// (ScriptGenerator), and the messages it sends. This says, as the project is built, which of the marked can never be
// used and why: a method no connection can call, and a message no connection can hear.
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using static Fluxion.Core.Generators.SceneGenerator;

namespace Fluxion.Core.Generators;

[Generator(LanguageNames.CSharp)]
public sealed class ConnectionGenerator : IIncrementalGenerator
{
    internal const string ConnectableName = "Fluxion.Core.Scripting.ConnectableAttribute";
    private const string SendsName = "Fluxion.Core.Scripting.SendsAttribute";
    private const string MessageName = "Fluxion.Core.Messages.MessageAttribute";
    private const string ScriptName = "Fluxion.Core.Scripting.Script";
    private const string EntityName = "Fluxion.Core.World.Entity";
    private const string Handle = "handle";

    private static readonly DiagnosticDescriptor NotCalled = new(
        "FXCORE009", "A method no scene can have called", "{0} is marked [Connectable], and no scene can have it called: {1}",
        "Fluxion.Core", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static readonly DiagnosticDescriptor NotSent = new(
        "FXCORE010", "A message no scene can hear", "{0} is sent by {1}, and no scene can have anything called by it: {2}",
        "Fluxion.Core", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    /// <summary>What is wrong and where; <paramref name="Sender"/> is empty for a method.</summary>
    /// <param name="IsQuiet">Nobody said that a scene is to hear it: it is told of, and warned of not at all.</param>
    private sealed record Wrong(string Name, string Sender, string Why, Location? Where, bool IsQuiet = false);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var methods = context.SyntaxProvider.ForAttributeWithMetadataName(ConnectableName, static (_, _) => true, static (marked, _) => CheckMethod(marked));
        var senders = context.SyntaxProvider.ForAttributeWithMetadataName(SendsName, static (_, _) => true, static (marked, _) => CheckSender(marked));
        var messages = context.SyntaxProvider.ForAttributeWithMetadataName(MessageName, static (_, _) => true, static (marked, _) => CheckNested(marked));
        context.RegisterSourceOutput(methods, static (output, wrong) => Report(output, wrong));
        context.RegisterSourceOutput(senders, static (output, all) =>
        {
            foreach (var wrong in all) Report(output, wrong);
        });
        context.RegisterSourceOutput(messages, static (output, wrong) => Report(output, wrong));
    }

    private static void Report(SourceProductionContext output, Wrong? wrong)
    {
        if (wrong == null) return;
        output.ReportDiagnostic(wrong.Sender.Length == 0
            ? Diagnostic.Create(NotCalled, wrong.Where, wrong.Name, wrong.Why)
            : Diagnostic.Create(NotSent, wrong.Where, wrong.IsQuiet ? DiagnosticSeverity.Info : NotSent.DefaultSeverity, additionalLocations: null, properties: null, wrong.Name, wrong.Sender, wrong.Why));
    }

    private static Wrong? CheckMethod(GeneratorAttributeSyntaxContext marked)
    {
        if (marked.TargetSymbol is not IMethodSymbol method) return null;
        var why = !IsScript(method.ContainingType) ? "it is on no script" : WhyNotCalled(method, out _);
        if (why == null && method.ContainingType.GetMembers(method.Name).OfType<IMethodSymbol>().First(IsMarked) is var first
            && !SymbolEqualityComparer.Default.Equals(first, method))
            why = $"another {method.Name} is marked before it, and a scene knows a method by its name alone";
        return why == null ? null : new($"{FullName(method.ContainingType)}.{method.Name}", "", why, method.Locations.FirstOrDefault());
    }

    private static List<Wrong> CheckSender(GeneratorAttributeSyntaxContext marked)
    {
        var all = new List<Wrong>();
        foreach (var attribute in marked.Attributes)
            if (attribute.ConstructorArguments.Length == 1 && attribute.ConstructorArguments[0].Value is ITypeSymbol message && WhyNotHeard(message) is { } why)
                all.Add(new(message.ToDisplayString(), marked.TargetSymbol.Name, why, attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation()));
        return all;
    }

    /// <summary>A message declared in a script is one it sends: to scenes only where all may see it, as what is kept to the code is nobody else's matter.</summary>
    private static Wrong? CheckNested(GeneratorAttributeSyntaxContext marked) =>
        marked.TargetSymbol is INamedTypeSymbol { ContainingType: { } sender } message && IsScript(sender) && ApiGenerator.Visible(message) && WhyNotHeard(message) is { } why
            ? new(message.ToDisplayString(), sender.Name, why, message.Locations.FirstOrDefault(), IsQuiet: true) : null;

    private static bool IsMarked(IMethodSymbol method) => AttributeOf(method, ConnectableName) != null;

    internal static bool IsScript(INamedTypeSymbol type)
    {
        for (var level = type; level != null; level = level.BaseType)
            if (level.ToDisplayString() == ScriptName) return true;
        return false;
    }

    /// <summary>Why no connection hears a message; null when one can.</summary>
    private static string? WhyNotHeard(ITypeSymbol message)
    {
        if (message is not INamedTypeSymbol { TypeKind: TypeKind.Struct } named) return "a message is a struct";
        if (AttributeOf(named, MessageName) == null) return "it is not marked [Message]";
        if (named.IsGenericType) return "it is generic";
        if (!ApiGenerator.Visible(named)) return "it is not public, or what it is in is not";
        foreach (var field in Fields(named))
        {
            if (field.Type.IsUnmanagedType) continue;
            return field.Type.ToDisplayString() == EntityName ? $"its {NameOf(field)} is an Entity, which a message holds as an EntityId"
                : $"its {NameOf(field)} is a {field.Type.ToDisplayString()}, and a message holds only numbers, enums, entities' ids and plain structs of them";
        }
        return null;
    }

    /// <summary>Why no connection can call a method, with what it takes, as the API names it; null when one can.</summary>
    private static string? WhyNotCalled(IMethodSymbol method, out List<string> parameters)
    {
        parameters = [];
        if (method.DeclaredAccessibility != Accessibility.Public) return "it is not public";
        if (method.IsStatic) return "it is static, and is called on no script";
        if (method.IsGenericMethod) return "it is generic";
        var describer = new ApiGenerator.Describer();
        foreach (var parameter in method.Parameters)
        {
            if (parameter.RefKind is not (RefKind.None or RefKind.In)) return $"it takes {parameter.Name} by reference";
            var type = describer.NameOf(parameter.Type, returned: false, out var why);
            // The one other thing held by a handle is a resource, and a handle does not say of what sort.
            if (type == Handle && parameter.Type is INamedTypeSymbol { IsGenericType: true }) return $"{parameter.Name}: a scene gives no {parameter.Type.ToDisplayString()}";
            if (type == null) return $"{parameter.Name}: {why}";
            parameters.Add($"new({Literal(parameter.Name)}, {Literal(type)}{(DefaultOf(parameter, type) is { } given ? ", " + given : "")}){ApiGenerator.SaidOf(parameter)}");
        }
        return null;
    }

    /// <summary>As the API's, and beside those a text, and 0 for no entity and for a struct with nothing in it.</summary>
    private static string? DefaultOf(IParameterSymbol parameter, string type) =>
        !parameter.HasExplicitDefaultValue ? null
        : parameter.ExplicitDefaultValue is string text ? Literal(text)
        : type == "text" ? "\"\""
        : parameter.ExplicitDefaultValue is null ? "0UL"
        : ApiGenerator.DefaultOf(parameter);

    /// <summary>The code of a script's list of what a scene may have called: its marked methods, its own before its base's.</summary>
    internal static string AnswersOf(INamedTypeSymbol type, string typeName)
    {
        var answers = new StringBuilder();
        var seen = new HashSet<string>();
        for (var level = type; level != null && level.ToDisplayString() != ScriptName; level = level.BaseType)
            foreach (var method in level.GetMembers().OfType<IMethodSymbol>())
            {
                if (!IsMarked(method) || WhyNotCalled(method, out var parameters) != null || !seen.Add(method.Name)) continue;
                var arguments = string.Join(", ", method.Parameters.Select((parameter, index) => ApiGenerator.Argument(parameter.Type, index)));
                var call = $"(({typeName})script).{method.Name}({arguments})";
                // What no other language holds is let go.
                var gives = new ApiGenerator.Describer().GivenBy(method, call, out _) ?? new(call + ";", null, null);
                answers.Append("                new(").Append(Literal(method.Name)).Append(", ").Append(ApiGenerator.DocLiteral(method)).Append(", [")
                    .Append(string.Join(", ", parameters)).Append("], ").Append(gives.Result == null ? "null" : Literal(gives.Result))
                    .Append(", static (script, args, result) => { ").Append(gives.Body).Append(" })").Append(ApiGenerator.SaidOf(method, gives)).AppendLine(",");
            }
        return answers.ToString();
    }
}
