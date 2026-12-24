// SPDX-License-Identifier: MIT OR Apache-2.0
// Every class made from Fluxion.Core.World.GameSystem gets its phase and its
// order written at compile time, from its RunIn, RunAfter, RunBefore
// and RunsStill attributes, and handed to the engine by a module initializer: no reflection
// when the program runs, so it runs compiled ahead of time.
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fluxion.Core.Generators;

[Generator(LanguageNames.CSharp)]
public sealed class SystemGenerator : IIncrementalGenerator
{
    private const string GameSystemName = "Fluxion.Core.World.GameSystem";
    private const string RunInName = "Fluxion.Core.World.RunInAttribute";
    private const string RunAfterName = "Fluxion.Core.World.RunAfterAttribute";
    private const string RunBeforeName = "Fluxion.Core.World.RunBeforeAttribute";
    private const string RunsStillName = "Fluxion.Core.World.RunsStillAttribute";
    private const string World = "global::Fluxion.Core.World.";
    /// <summary>Phase.Update's value: where a system with no RunIn runs.</summary>
    private const int UpdatePhase = 3;

    private static readonly DiagnosticDescriptor CannotDescribe = new(
        "FXCORE001", "A system that cannot be described", "{0} cannot be described: {1}",
        "Fluxion.Core", DiagnosticSeverity.Error, isEnabledByDefault: true);

    private sealed record SystemInfo(string TypeName, string? Description, string? Problem, Location? Where);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var systems = context.SyntaxProvider.CreateSyntaxProvider(
            static (node, _) => node is ClassDeclarationSyntax { BaseList: not null },
            static (declared, token) => Describe(declared, token));
        context.RegisterSourceOutput(systems.Where(static system => system != null).Collect(), Emit);
    }

    private static SystemInfo? Describe(GeneratorSyntaxContext declared, CancellationToken token)
    {
        if (declared.SemanticModel.GetDeclaredSymbol(declared.Node, token) is not INamedTypeSymbol type || type.IsAbstract || !IsSystem(type))
            return null;
        var typeName = TypeOf(type.IsGenericType ? type.ConstructUnboundGenericType() : type);
        var where = type.Locations.FirstOrDefault();
        if (Unreachable(type) is { } hidden) return new(typeName, null, $"{hidden} is private or protected; make it internal or public", where);

        int phase = UpdatePhase, band = 0, pause = 0;
        var runsStill = false;
        var after = new List<string>();
        var before = new List<string>();
        foreach (var attribute in type.GetAttributes())
        {
            var name = attribute.AttributeClass?.ToDisplayString();
            if (name == RunInName)
            {
                if (attribute.ConstructorArguments.Length > 0 && attribute.ConstructorArguments[0].Value is int given) phase = given;
                foreach (var named in attribute.NamedArguments)
                {
                    if (named.Key == "Band" && named.Value.Value is int givenBand) band = givenBand;
                    else if (named.Key == "Pause" && named.Value.Value is int givenPause) pause = givenPause;
                }
                continue;
            }
            runsStill |= name == RunsStillName;
            if (name != RunAfterName && name != RunBeforeName) continue;
            foreach (var argument in attribute.ConstructorArguments)
                foreach (var value in argument.Kind == TypedConstantKind.Array ? argument.Values : ImmutableArray.Create(argument))
                {
                    if (value.Value is not INamedTypeSymbol ordered) continue;
                    if (!IsSystem(ordered)) return new(typeName, null, $"{ordered.ToDisplayString()} it is ordered by is not a GameSystem", where);
                    if (Unreachable(ordered) is { } hiddenOrdered)
                        return new(typeName, null, $"{hiddenOrdered}, which it is ordered by, is private or protected", where);
                    (name == RunAfterName ? after : before).Add($"typeof({TypeOf(ordered)})");
                }
        }
        var description = $"new {World}SystemDescription(({World}Phase)({phase}), ({World}SystemBand)({band}), " +
                          $"({World}PauseBehavior)({pause}), [{string.Join(", ", after)}], [{string.Join(", ", before)}], {(runsStill ? "true" : "false")})";
        return new(typeName, description, null, where);
    }

    private static bool IsSystem(ITypeSymbol type)
    {
        for (var baseType = type.BaseType; baseType != null; baseType = baseType.BaseType)
            if (baseType.ToDisplayString() == GameSystemName) return true;
        return false;
    }

    /// <summary>The type, or one it is nested in, that the registration's typeof cannot name.</summary>
    private static string? Unreachable(INamedTypeSymbol type)
    {
        for (var outer = type; outer != null; outer = outer.ContainingType)
            if (outer.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal)
                return outer.Name;
        return null;
    }

    private static string TypeOf(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);

    private static void Emit(SourceProductionContext context, ImmutableArray<SystemInfo?> systems)
    {
        if (systems.IsDefaultOrEmpty) return;
        var source = new StringBuilder();
        source.AppendLine("// <auto-generated/> by Fluxion.Core.Generators: each GameSystem's phase and order.");
        source.AppendLine("namespace Fluxion.Core.Generated;");
        source.AppendLine("file static class SystemRegistration");
        source.AppendLine("{");
        source.AppendLine("    [global::System.Runtime.CompilerServices.ModuleInitializer]");
        source.AppendLine("    internal static void Register()");
        source.AppendLine("    {");
        // A partial class is declared more than once.
        var written = new HashSet<string>();
        foreach (var system in systems)
        {
            if (system == null || !written.Add(system.TypeName)) continue;
            if (system.Problem != null)
            {
                context.ReportDiagnostic(Diagnostic.Create(CannotDescribe, system.Where, system.TypeName, system.Problem));
                continue;
            }
            source.Append("        ").Append(World).Append("SystemDescriptions.Add(typeof(").Append(system.TypeName).Append("), ")
                  .Append(system.Description).AppendLine(");");
        }
        source.AppendLine("    }");
        source.AppendLine("}");
        context.AddSource("SystemRegistration.g.cs", source.ToString());
    }
}
