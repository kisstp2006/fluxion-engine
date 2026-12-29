// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Fluxion.Scripting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;
using CompilerDiagnostic = Microsoft.CodeAnalysis.Diagnostic;
using Diagnostic = Fluxion.Scripting.Diagnostic;

namespace Fluxion.Plugins.Scripting;

/// <summary>
/// Compiles a C# project in this process, as its last MSBuild build did: the same sources, references, source
/// generators and their options, which that build wrote to <c>obj/fluxion-compile.txt</c> (the engine's
/// <c>Fluxion.props</c> has it write them). A save is compiled again from the files written since: the rest of the
/// compilation and the generators' work are kept, and the code is given in memory with its symbols.
/// <para>What is MSBuild's stays MSBuild's: a changed project file, a source added or taken away, a restore, and the
/// analyzers that only warn. For those the project is built with MSBuild, and a compiler is made again from what that
/// build wrote.</para>
/// </summary>
public sealed partial class ProjectCompiler : IDisposable
{
    /// <summary>The file in the project's <c>obj</c> folder that a build writes the compiler's inputs to.</summary>
    public const string InputsFile = "fluxion-compile.txt";
    private const string CompilesAtRunTime = "A development run compiles and loads the project's code, which only a build run by the JIT can do.";

    private readonly string _project;
    private readonly CSharpParseOptions _parse;
    private readonly Dictionary<string, Source> _sources = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Additional> _additional = new(StringComparer.OrdinalIgnoreCase);
    private readonly GeneratorContext _generators;
    private readonly EmitOptions _emit = new(debugInformationFormat: DebugInformationFormat.PortablePdb);
    private readonly HashSet<string> _allOf;
    /// <summary>The first line of each source that is another than it was, until it is told.</summary>
    private readonly Dictionary<string, int> _changed = new(StringComparer.OrdinalIgnoreCase);
    private CSharpCompilation _compilation;
    private GeneratorDriver _driver;

    private sealed record Source(SyntaxTree Tree, DateTime Written);
    private sealed record Additional(AdditionalText Text, DateTime Written);

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = CompilesAtRunTime)]
    private ProjectCompiler(string project, CompileInputs inputs)
    {
        _project = project;
        OutputPath = inputs.Output;
        Uses = inputs.Uses;
        Generators = inputs.Generators;
        Made = inputs.Made;
        var said = File.ReadAllText(project);
        _allOf = EndingsTaken(said);
        _parse = new CSharpParseOptions(inputs.Language, DocumentationMode.Parse, SourceCodeKind.Regular, inputs.Defines);
        var trees = new List<SyntaxTree>();
        foreach (var path in inputs.Sources)
        {
            var source = new Source(Parse(path), File.GetLastWriteTimeUtc(path));
            _sources[path] = source;
            trees.Add(source.Tree);
        }
        var references = inputs.References.Select(path =>
            MetadataReference.CreateFromImage(File.ReadAllBytes(path), filePath: path)).ToList();
        _compilation = CSharpCompilation.Create(inputs.Assembly, trees, references, inputs.Options);
        _generators = new GeneratorContext($"{Path.GetFileNameWithoutExtension(project)} generators");
        var generatorFiles = inputs.Generators.Select(path => new AnalyzerFileReference(path, _generators)).ToList();
        foreach (var path in inputs.Generators) _generators.AddDependencyLocation(path);
        var generators = generatorFiles.SelectMany(file => file.GetGenerators(LanguageNames.CSharp));
        foreach (var path in inputs.Additional) _additional[path] = new Additional(new FileText(path), File.GetLastWriteTimeUtc(path));
        var configs = inputs.OptionFiles.Select(path => AnalyzerConfig.Parse(SourceText.From(File.ReadAllText(path)), path));
        _driver = CSharpGeneratorDriver.Create(generators, _additional.Values.Select(additional => additional.Text), _parse,
                                               new ConfigOptions(AnalyzerConfigSet.Create(configs.ToImmutableArray())));
    }

    /// <summary>Where a build writes the project's assembly.</summary>
    public string OutputPath { get; }

    /// <summary>The assemblies it runs with.</summary>
    internal IReadOnlyList<UsedAssembly> Uses { get; }

    /// <summary>The files of its source generators.</summary>
    internal IReadOnlyList<string> Generators { get; }

    /// <summary>What the program is made of beside what the compiler is given.</summary>
    internal ProgramParts Made { get; }

    /// <summary>What a build says a program is made of beside the code and the assemblies it uses.</summary>
    /// <param name="Engine">The folder of the engine.</param>
    /// <param name="Libraries">The folder with the libraries the engine is made of, each in one of its own.</param>
    /// <param name="Makers">The projects its generators are built from.</param>
    /// <param name="Inside">Files put into its assembly.</param>
    /// <param name="Beside">Files copied beside it, and its icon.</param>
    internal sealed record ProgramParts(string Engine, string Libraries, IReadOnlyList<string> Makers, IReadOnlyList<string> Inside, IReadOnlyList<string> Beside);

    /// <summary>An assembly's file, and the project it was built from; empty for a package's and .NET's own.</summary>
    internal sealed record UsedAssembly(string File, string Project);

    /// <summary>The compiler of <paramref name="project"/> from what its last build wrote, or null when no build
    /// wrote it: a project that does not import the engine's <c>Fluxion.props</c>, or one never built. The build wrote it
    /// to the project's <c>obj</c> folder unless <paramref name="objFolder"/> says where: whoever does says too whether
    /// that is still so, and takes the project's own files as there are now (<see cref="TakeFiles"/>): one gone since is left
    /// out.</summary>
    public static ProjectCompiler? For(string project, string? objFolder = null)
    {
        project = Path.GetFullPath(project);
        var folder = Path.GetDirectoryName(project)! + Path.DirectorySeparatorChar;
        var inputs = Path.Combine(objFolder ?? Path.Combine(folder, "obj"), InputsFile);
        if (!File.Exists(inputs) || objFolder is null && File.GetLastWriteTimeUtc(inputs) < File.GetLastWriteTimeUtc(project)) return null;
        var read = CompileInputs.Read(File.ReadAllLines(inputs));
        if (objFolder is not null) read.Sources.RemoveAll(path => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && !File.Exists(path));
        // Of the kinds it takes all of, those that are there now are given to it by whoever follows them.
        var taken = EndingsTaken(File.ReadAllText(project));
        read.Additional.RemoveAll(path => taken.Contains(Path.GetExtension(path)) && !File.Exists(path));
        return read.Sources.All(File.Exists) && read.References.All(File.Exists) && read.Additional.All(File.Exists) ? new ProjectCompiler(project, read) : null;
    }

    /// <summary>Whether a project file picks its sources, so that only MSBuild knows which they are, rather than takes all
    /// there are in its folder.</summary>
    internal static bool PicksSources(string projectFile) =>
        projectFile.Contains("<Compile ", StringComparison.Ordinal) || projectFile.Contains("EnableDefault", StringComparison.Ordinal);

    /// <summary>Takes the project's files as they are found now, some new and some gone. The <paramref name="sources"/> are
    /// null where the project file picks them.</summary>
    internal void TakeFiles(IReadOnlyCollection<string>? sources, IReadOnlyCollection<string> others)
    {
        if (sources is not null)
        {
            var folder = Path.GetDirectoryName(_project)! + Path.DirectorySeparatorChar;
            var here = _sources.Keys.Where(path => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) && !IsBuilt(Path.GetRelativePath(folder, path)))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var path in here.Except(sources, StringComparer.OrdinalIgnoreCase))
            {
                _compilation = _compilation.RemoveSyntaxTrees(_sources[path].Tree);
                _sources.Remove(path);
                lock (_changed) _changed.Remove(path);
            }
            foreach (var path in sources.Except(here, StringComparer.OrdinalIgnoreCase))
            {
                var source = new Source(Parse(path), File.GetLastWriteTimeUtc(path));
                _sources[path] = source;
                _compilation = _compilation.AddSyntaxTrees(source.Tree);
                lock (_changed) _changed[path] = 1;
            }
        }
        foreach (var ending in _allOf)
        {
            var found = others.Where(path => Path.GetExtension(path) == ending).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var path in _additional.Keys.Where(path => Path.GetExtension(path) == ending && !found.Contains(path)).ToList())
            {
                _driver = _driver.RemoveAdditionalTexts([_additional[path].Text]);
                _additional.Remove(path);
            }
            foreach (var path in found.Where(path => !_additional.ContainsKey(path)))
            {
                var text = new FileText(path);
                _additional[path] = new Additional(text, File.GetLastWriteTimeUtc(path));
                _driver = _driver.AddAdditionalTexts([text]);
            }
        }
    }

    [GeneratedRegex("""<AdditionalFiles\s[^>]*?Include="([^"]*)""")]
    private static partial Regex AdditionalFiles();

    /// <summary>The endings of the files a project file gives the generators every one of, <c>**/*.uid</c>.</summary>
    internal static HashSet<string> EndingsTaken(string projectFile) =>
        [.. AdditionalFiles().Matches(projectFile).SelectMany(taken => taken.Groups[1].Value.Split(';')).Select(static taken => taken.Trim())
            .Where(taken => taken.Contains("**/*.", StringComparison.Ordinal)).Select(taken => taken[taken.LastIndexOf('.')..])];

    /// <summary>Whether a file, by its path inside the project, is one a build made or a tool keeps: it is below
    /// <c>bin</c>, <c>obj</c> or a hidden folder.</summary>
    internal static bool IsBuilt(string relative) =>
        relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).SkipLast(1).Any(static folder => IsBuiltFolder(folder));

    internal static bool IsBuiltFolder(ReadOnlySpan<char> name) =>
        name.StartsWith('.') || name.Equals("bin", StringComparison.OrdinalIgnoreCase) || name.Equals("obj", StringComparison.OrdinalIgnoreCase);

    /// <summary>What was said of a file that could not be read at the last compile; null when all were.</summary>
    internal string? Unread { get; private set; }

    /// <summary>The project compiled from its files as they are now: each file written since the last compile is read
    /// again. Gives the code and its symbols in memory, or the errors, with every error and warning the compiler and
    /// the generators said. Without <paramref name="withSymbols"/>, for code nobody will debug, it is quicker.</summary>
    public ProjectBuildResult Compile(bool withSymbols = true)
    {
        var problems = new List<Diagnostic>();
        Unread = null;
        foreach (var (path, held) in _sources.ToList())
        {
            var written = File.GetLastWriteTimeUtc(path);
            if (written == held.Written) continue;
            try
            {
                var tree = Parse(path);
                _compilation = _compilation.ReplaceSyntaxTree(held.Tree, tree);
                if (tree.GetChangedSpans(held.Tree) is [var first, ..])
                    lock (_changed) _changed[path] = tree.GetLineSpan(first).StartLinePosition.Line + 1;
                _sources[path] = new Source(tree, written);
            }
            catch (IOException unread)
            {
                Unread = unread.Message;
                problems.Add(new Diagnostic(Severity.Error, $"the file could not be read: {unread.Message}", path, 0, 0, 0));
            }
        }
        foreach (var (path, held) in _additional.ToList())
        {
            var written = File.GetLastWriteTimeUtc(path);
            if (written == held.Written) continue;
            var text = new FileText(path);
            _driver = _driver.ReplaceAdditionalText(held.Text, text);
            _additional[path] = new Additional(text, written);
        }
        if (problems.Count > 0) return new ProjectBuildResult(_project, null, problems);

        _driver = _driver.RunGeneratorsAndUpdateCompilation(_compilation, out var generated, out var generatorSaid);
        using var image = new MemoryStream();
        using var symbols = new MemoryStream();
        var emitted = generated.Emit(image, withSymbols ? symbols : null, options: _emit);
        foreach (var said in generatorSaid.Concat(emitted.Diagnostics))
            if (said.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning && !said.IsSuppressed) problems.Add(Said(said));
        return emitted.Success
            ? new ProjectBuildResult(_project, problems, image.ToArray(), withSymbols ? symbols.ToArray() : null)
            : new ProjectBuildResult(_project, null, problems);
    }

    /// <summary>Where the project's sources were written anew since this was asked last: the first line of each, from one.</summary>
    internal IReadOnlyList<(string File, int Line)> TakeChanged()
    {
        // It may be asked while the code is compiled to be quick the next time.
        lock (_changed)
        {
            (string, int)[] changed = [.. _changed.Select(place => (place.Key, place.Value))];
            _changed.Clear();
            return changed;
        }
    }

    /// <summary>The file and the line, from one, where the project's own sources declare a type, or a <paramref name="member"/> of
    /// it. Of a type in several parts it is the one with a constructor, else the first.</summary>
    /// <param name="type">As <see cref="Type.FullName"/> has it.</param>
    internal (string File, int Line)? PlaceOf(string type, string? member)
    {
        // The code before the generators added theirs, so that no file of theirs is given.
        if (_compilation.Assembly.GetTypeByMetadataName(type) is not { } declared) return null;
        var places = member is null ? declared.Locations : [.. declared.GetMembers(member).SelectMany(static found => found.Locations)];
        if (member is null && places.Length > 1 && declared.InstanceConstructors.FirstOrDefault(static constructor => !constructor.IsImplicitlyDeclared) is { } made)
            places = [.. places.OrderBy(place => place.SourceTree != made.Locations[0].SourceTree)];
        if (places.FirstOrDefault(static place => place.IsInSource) is not { } first) return null;
        var line = first.GetLineSpan();
        return (line.Path, line.StartLinePosition.Line + 1);
    }

    /// <summary>Compiles from now on against <paramref name="image"/> in place of the reference to the assembly named
    /// <paramref name="assembly"/>: the newer code of another project this one uses, compiled in memory. Whether this
    /// project references it.</summary>
    public bool Reference(string assembly, byte[] image)
    {
        foreach (var reference in _compilation.References)
            if (reference is PortableExecutableReference { FilePath: { } path }
                && string.Equals(Path.GetFileNameWithoutExtension(path), assembly, StringComparison.OrdinalIgnoreCase))
            {
                _compilation = _compilation.ReplaceReference(reference, MetadataReference.CreateFromImage(image, filePath: path));
                return true;
            }
        return false;
    }

    private SyntaxTree Parse(string path)
    {
        using var file = File.OpenRead(path);
        return CSharpSyntaxTree.ParseText(SourceText.From(file, checksumAlgorithm: SourceHashAlgorithm.Sha256, canBeEmbedded: true), _parse, path);
    }

    /// <summary>A compiler's diagnostic as the host keeps it: its code and message, where it is, and the code's
    /// number (<c>CS0103</c> is 103).</summary>
    private static Diagnostic Said(CompilerDiagnostic said)
    {
        var where = said.Location.GetMappedLineSpan();
        var digits = said.Id.Length;
        while (digits > 0 && char.IsAsciiDigit(said.Id[digits - 1])) digits--;
        _ = int.TryParse(said.Id.AsSpan(digits), NumberStyles.None, CultureInfo.InvariantCulture, out var number);
        return new Diagnostic(said.Severity == DiagnosticSeverity.Error ? Severity.Error : Severity.Warning,
                              $"{said.Id}: {said.GetMessage(CultureInfo.InvariantCulture)}", where.Path ?? "",
                              where.IsValid ? (uint)where.StartLinePosition.Line + 1 : 0,
                              where.IsValid ? (uint)where.StartLinePosition.Character + 1 : 0, number);
    }

    public void Dispose() => _generators.Unload();

    /// <summary>What a build wrote of its compiler's inputs.</summary>
    private sealed class CompileInputs
    {
        public string Assembly = "", Output = "", Engine = "", Libraries = "";
        public readonly List<UsedAssembly> Uses = [];
        public LanguageVersion Language = LanguageVersion.Default;
        public string[] Defines = [];
        public CSharpCompilationOptions Options = new(OutputKind.DynamicallyLinkedLibrary);
        public readonly List<string> Sources = [], References = [], Generators = [], OptionFiles = [], Additional = [], Makers = [], Inside = [], Beside = [];
        public ProgramParts Made => new(Engine, Libraries, Makers, Inside, Beside);

        public static CompileInputs Read(string[] lines)
        {
            var inputs = new CompileInputs();
            string kind = "", nullable = "", allowUnsafe = "", optimize = "", overflow = "";
            string[] suppressed = [];
            foreach (var line in lines)
            {
                var equals = line.IndexOf('=');
                if (equals <= 0) continue;
                var value = line[(equals + 1)..].Trim();
                switch (line[..equals])
                {
                    case "assembly": inputs.Assembly = value; break;
                    case "output": inputs.Output = value; break;
                    case "uses" when value.Split('|') is [var assembly, var project]: inputs.Uses.Add(new UsedAssembly(assembly, project)); break;
                    case "kind": kind = value; break;
                    case "language":
                        if (!LanguageVersionFacts.TryParse(value, out inputs.Language)) inputs.Language = LanguageVersion.Default;
                        break;
                    case "nullable": nullable = value; break;
                    case "unsafe": allowUnsafe = value; break;
                    case "optimize": optimize = value; break;
                    case "checked": overflow = value; break;
                    case "defines": inputs.Defines = List(value); break;
                    case "nowarn": suppressed = List(value); break;
                    case "source": inputs.Sources.Add(value); break;
                    case "reference": inputs.References.Add(value); break;
                    case "generator": inputs.Generators.Add(value); break;
                    case "options": inputs.OptionFiles.Add(value); break;
                    case "additional": inputs.Additional.Add(value); break;
                    case "engine": inputs.Engine = value; break;
                    case "libraries": inputs.Libraries = value; break;
                    case "maker" when value.Length > 0: inputs.Makers.Add(value); break;
                    case "inside": inputs.Inside.Add(value); break;
                    case "beside": inputs.Beside.Add(value); break;
                }
            }
            inputs.Options = new CSharpCompilationOptions(
                kind switch { "Exe" => OutputKind.ConsoleApplication, "WinExe" => OutputKind.WindowsApplication, _ => OutputKind.DynamicallyLinkedLibrary },
                nullableContextOptions: nullable switch
                {
                    "enable" => NullableContextOptions.Enable,
                    "warnings" => NullableContextOptions.Warnings,
                    "annotations" => NullableContextOptions.Annotations,
                    _ => NullableContextOptions.Disable,
                },
                allowUnsafe: IsTrue(allowUnsafe), optimizationLevel: IsTrue(optimize) ? OptimizationLevel.Release : OptimizationLevel.Debug,
                checkOverflow: IsTrue(overflow),
                // The same code gives the same assembly, by which it is known that nothing changed.
                deterministic: true,
                specificDiagnosticOptions: suppressed.Select(code => KeyValuePair.Create(char.IsAsciiDigit(code[0]) ? "CS" + code.PadLeft(4, '0') : code, ReportDiagnostic.Suppress)));
            return inputs;
        }

        private static string[] List(string value) => value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        private static bool IsTrue(string value) => value.Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Where the project's source generators are loaded: from their bytes, so the files stay free to be built
    /// again, and unloaded with the compiler. The compiler's own assemblies come from the default context.</summary>
    private sealed class GeneratorContext(string name) : AssemblyLoadContext(name, isCollectible: true), IAnalyzerAssemblyLoader
    {
        private readonly Dictionary<string, Assembly> _loaded = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);

        public void AddDependencyLocation(string fullPath) => _files.TryAdd(Path.GetFileNameWithoutExtension(fullPath), fullPath);

        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = CompilesAtRunTime)]
        public Assembly LoadFromPath(string fullPath)
        {
            if (_loaded.TryGetValue(fullPath, out var known)) return known;
            using var image = new MemoryStream(File.ReadAllBytes(fullPath), writable: false);
            return _loaded[fullPath] = LoadFromStream(image);
        }

        /// <summary>One generator's assembly may use another's, as .NET's own do.</summary>
        protected override Assembly? Load(AssemblyName assemblyName) =>
            assemblyName.Name is { } name && _files.TryGetValue(name, out var file) ? LoadFromPath(file) : null;
    }

    /// <summary>A file the generators are given beside the sources, read when they ask.</summary>
    private sealed class FileText(string path) : AdditionalText
    {
        public override string Path => path;

        public override SourceText? GetText(CancellationToken cancellationToken = default)
        {
            try { return SourceText.From(File.ReadAllText(path)); }
            catch (Exception gone) when (gone is FileNotFoundException or DirectoryNotFoundException)
            {
                // It was moved while the code was compiled, and is compiled again for that.
                return null;
            }
        }
    }

    /// <summary>The generators' options, from the project's <c>.editorconfig</c> files and the build's own, as the
    /// compiler run by MSBuild gives them.</summary>
    private sealed class ConfigOptions(AnalyzerConfigSet set) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options(set.GlobalConfigOptions.AnalyzerOptions);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Options(set.GetOptionsForSourcePath(tree.FilePath).AnalyzerOptions);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Options(set.GetOptionsForSourcePath(textFile.Path).AnalyzerOptions);
    }

    private sealed class Options(ImmutableDictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
    }
}
