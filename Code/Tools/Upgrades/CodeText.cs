// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Fluxion.Core.Project;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fluxion.Upgrades;

/// <summary>The C# code of a project, read by what it means: with the assemblies of the engine that it is to fit, in which the old name of a thing is no longer there but what it
/// belongs to is. The project need not build for that, and is not built.</summary>
internal sealed class CodeText
{
    private const string Assemblies = "*.dll", Built = "bin/Release/net10.0", InPackage = "lib/net10.0", SharedByGames = "buildTransitive/Game.props";
    private static readonly string[] OfDotNet = ["System", "System.Collections.Generic", "System.IO", "System.Linq", "System.Net.Http", "System.Threading", "System.Threading.Tasks"];
    private static readonly CSharpParseOptions Parsing = new(LanguageVersion.Latest);
    private static readonly SymbolDisplayFormat FullName = new(typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

    private readonly List<MetadataReference> _references;
    private readonly SyntaxTree _usings;
    private readonly Dictionary<string, (byte[] Bytes, SyntaxTree Tree)> _files = new(StringComparer.OrdinalIgnoreCase);
    private CSharpCompilation? _compilation;

    /// <param name="projects">The C# projects of the game, as they may say what every file of theirs sees.</param>
    public CodeText(string engine, IEnumerable<byte[]> projects)
    {
        var catalog = new ProjectCatalog(engine);
        _references = [.. Directory.EnumerateFiles(RuntimeEnvironment.GetRuntimeDirectory(), "System*.dll").Concat(AssembliesOf(catalog)).DistinctBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .Select(static file => MetadataReference.CreateFromFile(file))];
        _usings = CSharpSyntaxTree.ParseText(string.Concat(UsingsOf(catalog, projects).Distinct().Select(static name => $"global using {name};\n")), Parsing);
    }

    /// <summary>The engine's own, which every project of a game may use.</summary>
    private static IEnumerable<string> AssembliesOf(ProjectCatalog catalog)
    {
        var folders = catalog.IsSource ? catalog.Modules.Select(module => Path.Combine(catalog.EngineFolder, Path.GetDirectoryName(module.Project)!, Built))
            : Directory.EnumerateDirectories(Path.Combine(catalog.EngineFolder, InstalledEngine.PackagesFolder)).SelectMany(Directory.EnumerateDirectories).Select(static version => Path.Combine(version, InPackage));
        return folders.Where(Directory.Exists).SelectMany(static folder => Directory.EnumerateFiles(folder, Assemblies));
    }

    /// <summary>What every file of a game sees without saying so: by .NET, by the engine, and by its own projects.</summary>
    private static IEnumerable<string> UsingsOf(ProjectCatalog catalog, IEnumerable<byte[]> projects)
    {
        string[] shared = catalog.IsSource ? [Path.Combine(catalog.EngineFolder, "Code/Engine/Core/Package", SharedByGames)]
            : [.. Directory.GetDirectories(Path.Combine(catalog.EngineFolder, InstalledEngine.PackagesFolder, "fluxion.core")).Select(static version => Path.Combine(version, SharedByGames))];
        var files = shared.Where(File.Exists).Select(File.ReadAllBytes).Concat(projects);
        return OfDotNet.Concat(files.SelectMany(static file => XElement.Load(new MemoryStream(file)).Descendants("Using")).Where(static each => each.Attribute("Alias") is null)
            .Select(static each => (string?)each.Attribute("Include")).OfType<string>());
    }

    /// <summary>Gives it the files as they are now.</summary>
    public void Take(IEnumerable<(string File, byte[] Bytes)> files)
    {
        foreach (var (file, bytes) in files)
        {
            if (_files.TryGetValue(file, out var held) && ReferenceEquals(held.Bytes, bytes)) continue;
            _files[file] = (bytes, CSharpSyntaxTree.ParseText(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'), Parsing, file));
            _compilation = null;
        }
        _compilation ??= CSharpCompilation.Create("Upgrade", [_usings, .. _files.Values.Select(static file => file.Tree)], _references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));
    }

    /// <summary>Every place that names a member of a type, or of one that derives from it.</summary>
    public IEnumerable<(string File, FileEdit Edit)> Renamed(string type, string member, string newName)
    {
        foreach (var (file, name, meaning) in NamesLike(member))
            if (IsMember(name, meaning, type)) yield return (file, EditOf(file, name.Identifier, newName));
        foreach (var (file, (_, tree)) in _files)
            foreach (var declared in tree.GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>().Where(static declared => declared.Modifiers.Any(SyntaxKind.OverrideKeyword)))
                if (NameOf(declared) is { } name && name.ValueText == member && _compilation!.GetSemanticModel(tree).GetDeclaredSymbol(declared)?.ContainingType is { } owner && Is(owner, type))
                    yield return (file, EditOf(file, name, newName));
    }

    private static SyntaxToken? NameOf(MemberDeclarationSyntax declared) => declared switch
    {
        PropertyDeclarationSyntax property => property.Identifier,
        MethodDeclarationSyntax method => method.Identifier,
        _ => null,
    };

    /// <summary>Every place that names a type. Where its namespace is another one and the file does not see that, the type is named whole.</summary>
    public IEnumerable<(string File, FileEdit Edit)> Renamed(string type, string newType)
    {
        var (space, name) = Parted(type);
        var (newSpace, newName) = Parted(newType);
        foreach (var (file, used, meaning) in NamesLike(name))
        {
            var found = meaning.GetSymbolInfo(used).Symbol;
            if (used.Parent is QualifiedNameSyntax { Right: var right } whole && right == used || used.Parent is MemberAccessExpressionSyntax { Name: var last } && last == used)
            {
                SyntaxNode left = used.Parent is QualifiedNameSyntax { Left: var before } ? before : ((MemberAccessExpressionSyntax)used.Parent).Expression;
                if (left.ToString().Replace("global::", "") != space) continue;
                yield return (file, EditOf(file, left, newSpace));
                yield return (file, EditOf(file, used.Identifier, newName));
            }
            // A name that means something else, as a type of the game's own, stays.
            else if (found is null ? Sees(used, space) : found.ToDisplayString(FullName) == type)
                yield return (file, EditOf(file, used.Identifier, newSpace == space || Sees(used, newSpace) ? newName : newType));
        }
    }

    private IEnumerable<(string File, SimpleNameSyntax Name, SemanticModel Meaning)> NamesLike(string name)
    {
        foreach (var (file, (_, tree)) in _files)
        {
            SemanticModel? meaning = null;
            foreach (var found in tree.GetRoot().DescendantNodes().OfType<SimpleNameSyntax>())
                if (found.Identifier.ValueText == name) yield return (file, found, meaning ??= _compilation!.GetSemanticModel(tree));
        }
    }

    /// <summary>Whether a name means a member of a type. The engine has it no more, so that it is known by what it is asked of.</summary>
    private static bool IsMember(SimpleNameSyntax name, SemanticModel meaning, string type)
    {
        // What is found is another thing, as a variable or a member that a deriving type has of its own, unless it stands for the engine's.
        if (meaning.GetSymbolInfo(name).Symbol is { } found) return found.ContainingType is { } owner && (found.IsOverride ? Is(owner, type) : found is not ILocalSymbol && owner.OriginalDefinition.ToDisplayString(FullName) == type);
        return OwnerOf(name, meaning) is { } asked && Is(asked, type);
    }

    /// <summary>The type of what a member is asked of that nobody has; null where the name is none of a member.</summary>
    private static ITypeSymbol? OwnerOf(SimpleNameSyntax name, SemanticModel meaning)
    {
        ITypeSymbol? Of(ExpressionSyntax value) => meaning.GetTypeInfo(value).Type ?? meaning.GetSymbolInfo(value).Symbol as ITypeSymbol;
        return name.Parent switch
        {
            MemberAccessExpressionSyntax access when access.Name == name => Of(access.Expression),
            MemberBindingExpressionSyntax => name.Ancestors().OfType<ConditionalAccessExpressionSyntax>().FirstOrDefault() is { } asked ? WithoutNull(Of(asked.Expression)) : null,
            AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax { Parent: ExpressionSyntax made } } given when given.Left == name => Of(made is WithExpressionSyntax copied ? copied.Expression : made),
            NameColonSyntax { Parent: SubpatternSyntax { Parent.Parent: RecursivePatternSyntax asked } } => WithoutNull(meaning.GetTypeInfo(asked).ConvertedType),
            QualifiedNameSyntax or AliasQualifiedNameSyntax or NameEqualsSyntax or NameColonSyntax => null,
            // Alone, it is a member of the class around it.
            _ => name.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() is { } around ? meaning.GetDeclaredSymbol(around) : null,
        };
    }

    private static ITypeSymbol? WithoutNull(ITypeSymbol? type) => type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [var inner] } ? inner : type;

    private static bool Is(ITypeSymbol type, string wanted)
    {
        for (var each = type; each is not null; each = each.BaseType)
            if (each.OriginalDefinition.ToDisplayString(FullName) == wanted) return true;
        return type.AllInterfaces.Any(each => each.OriginalDefinition.ToDisplayString(FullName) == wanted);
    }

    /// <summary>Whether a name may be used at a place without its namespace.</summary>
    private bool Sees(SyntaxNode place, string space)
    {
        static bool Names(IEnumerable<UsingDirectiveSyntax> usings, string space) => usings.Any(each => each.Alias is null && each.StaticKeyword.ValueText.Length == 0 && each.Name?.ToString() == space);
        var root = place.SyntaxTree.GetCompilationUnitRoot();
        return Names(root.Usings, space) || Names(_files.Values.Select(static file => file.Tree).Append(_usings).SelectMany(static tree => tree.GetCompilationUnitRoot().Usings).Where(static each => !each.GlobalKeyword.IsKind(SyntaxKind.None)), space)
            || place.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Any(around => around.Name.ToString() == space || around.Name.ToString().StartsWith(space + ".", StringComparison.Ordinal) || Names(around.Usings, space));
    }

    private static (string Space, string Name) Parted(string type) => type.LastIndexOf('.') is var dot and >= 0 ? (type[..dot], type[(dot + 1)..]) : ("", type);

    private FileEdit EditOf(string file, SyntaxToken token, string after) => EditOf(file, token.Span, after);
    private FileEdit EditOf(string file, SyntaxNode node, string after) => EditOf(file, node.Span, after);

    /// <summary>The compiler counts letters, and a file bytes.</summary>
    private FileEdit EditOf(string file, Microsoft.CodeAnalysis.Text.TextSpan span, string after)
    {
        var (bytes, tree) = _files[file];
        var text = tree.ToString();
        var mark = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        return new(mark + Encoding.UTF8.GetByteCount(text.AsSpan(0, span.Start)), Encoding.UTF8.GetByteCount(text.AsSpan(span.Start, span.Length)), after);
    }
}
