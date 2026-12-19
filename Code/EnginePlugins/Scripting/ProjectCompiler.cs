// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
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
public sealed class ProjectCompiler : IDisposable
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
    private CSharpCompilation _compilation;
    private GeneratorDriver _driver;

    private sealed record Source(SyntaxTree Tree, DateTime Written);
    private sealed record Additional(AdditionalText Text, DateTime Written);

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = CompilesAtRunTime)]
    private ProjectCompiler(string project, CompileInputs inputs)
    {
        _project = project;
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
        var generators = inputs.Generators.SelectMany(path => new AnalyzerFileReference(path, _generators).GetGenerators(LanguageNames.CSharp));
        foreach (var path in inputs.Additional) _additional[path] = new Additional(new FileText(path), File.GetLastWriteTimeUtc(path));
        var configs = inputs.OptionFiles.Select(path => AnalyzerConfig.Parse(SourceText.From(File.ReadAllText(path)), path));
        _driver = CSharpGeneratorDriver.Create(generators, _additional.Values.Select(additional => additional.Text), _parse,
                                               new ConfigOptions(AnalyzerConfigSet.Create(configs.ToImmutableArray())));
    }

    /// <summary>The compiler of <paramref name="project"/> from what its last build wrote, or null when no build
    /// wrote it: a project that does not import the engine's <c>Fluxion.props</c>, or one never built.</summary>
    public static ProjectCompiler? For(string project)
    {
        project = Path.GetFullPath(project);
        var inputs = Path.Combine(Path.GetDirectoryName(project)!, "obj", InputsFile);
        if (!File.Exists(inputs) || File.GetLastWriteTimeUtc(inputs) < File.GetLastWriteTimeUtc(project)) return null;
        var read = CompileInputs.Read(File.ReadAllLines(inputs));
        return read.Sources.All(File.Exists) && read.References.All(File.Exists) ? new ProjectCompiler(project, read) : null;
    }

    /// <summary>The project compiled from its files as they are now: each file written since the last compile is read
    /// again. Gives the code and its symbols in memory, or the errors, with every error and warning the compiler and
    /// the generators said.</summary>
    public ProjectBuildResult Compile()
    {
        var problems = new List<Diagnostic>();
        foreach (var (path, held) in _sources.ToList())
        {
            var written = File.GetLastWriteTimeUtc(path);
            if (written == held.Written) continue;
            try
            {
                var tree = Parse(path);
                _compilation = _compilation.ReplaceSyntaxTree(held.Tree, tree);
                _sources[path] = new Source(tree, written);
            }
            catch (IOException unread)
            {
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
        var emitted = generated.Emit(image, symbols, options: _emit);
        foreach (var said in generatorSaid.Concat(emitted.Diagnostics))
            if (said.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning && !said.IsSuppressed) problems.Add(Said(said));
        return emitted.Success
            ? new ProjectBuildResult(_project, problems, image.ToArray(), symbols.ToArray())
            : new ProjectBuildResult(_project, null, problems);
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
        public string Assembly = "";
        public LanguageVersion Language = LanguageVersion.Default;
        public string[] Defines = [];
        public CSharpCompilationOptions Options = new(OutputKind.DynamicallyLinkedLibrary);
        public readonly List<string> Sources = [], References = [], Generators = [], OptionFiles = [], Additional = [];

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

        public void AddDependencyLocation(string fullPath) { }

        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = CompilesAtRunTime)]
        public Assembly LoadFromPath(string fullPath)
        {
            if (_loaded.TryGetValue(fullPath, out var known)) return known;
            using var image = new MemoryStream(File.ReadAllBytes(fullPath), writable: false);
            return _loaded[fullPath] = LoadFromStream(image);
        }

        protected override Assembly? Load(AssemblyName assemblyName) => null;
    }

    /// <summary>A file the generators are given beside the sources, read when they ask.</summary>
    private sealed class FileText(string path) : AdditionalText
    {
        public override string Path => path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(File.ReadAllText(path));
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
