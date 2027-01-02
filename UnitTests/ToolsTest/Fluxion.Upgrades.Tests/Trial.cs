// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security.Cryptography;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Fluxion.Upgrades.Tests;

/// <summary>A made-up engine of a later number, a project that was made with the one before, and what is expected of them.</summary>
internal static class Trial
{
    public const string Old = "1.0.0-alpha.1", New = "1.0.0-alpha.2";
    private static readonly string Root = Directory.CreateTempSubdirectory("Fluxion upgrades ").FullName;
    private static readonly Lazy<string> MadeEngine = new(MakeEngine);
    private static int _folders;

    public static int Checks { get; private set; }
    public static string Engine => MadeEngine.Value;

    public static void Check(bool isSo, string what)
    {
        if (!isSo) throw new InvalidOperationException(what);
        Checks++;
    }

    public static void Same<T>(T found, T wanted, string what) => Check(EqualityComparer<T>.Default.Equals(found, wanted), $"{what}: {found} and not {wanted}");

    public static void Clean() => Directory.Delete(Root, recursive: true);

    public static void Write(string folder, string path, string text)
    {
        var file = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    public static string Read(string folder, string path) => File.ReadAllText(Path.Combine(folder, path));

    /// <summary>A project that names the older engine, with the files given.</summary>
    public static string Project(params ReadOnlySpan<(string Path, string Text)> files)
    {
        var project = Directory.CreateDirectory(Path.Combine(Root, $"{++_folders}", "Old Town")).FullName;
        Write(project, "Directory.Build.props", $"<Project>\n  <PropertyGroup>\n    <FluxionVersion>{Old}</FluxionVersion> <!-- the engine -->\n  </PropertyGroup>\n</Project>\n");
        Write(project, "Game/Game.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n    <Using Include=\"Made.Drawing\" />\n  </ItemGroup>\n</Project>\n");
        foreach (var (path, text) in files) Write(project, path, text);
        return project;
    }

    /// <summary>Every file of a folder with what is in it, but for what Fluxion keeps for itself.</summary>
    public static IReadOnlyList<string> Everything(string folder) =>
        [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(path => (Path: path, Name: Path.GetRelativePath(folder, path).Replace('\\', '/')))
            .Where(static file => !file.Name.StartsWith(".fluxion/", StringComparison.Ordinal)).OrderBy(static file => file.Name, StringComparer.Ordinal)
            .Select(static file => $"{file.Name} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file.Path)))}")];

    /// <summary>As an engine is installed: its number, its templates and its packages.</summary>
    private static string MakeEngine()
    {
        var engine = Path.Combine(Root, "engine");
        Write(engine, "engine.json", $$"""{ "fluxion_engine": 1, "version": "{{New}}", "modules": [] }""");
        Write(engine, "Templates/empty/template.xml", """<Template Name="Empty" Description="Nothing" Group="Games" Order="1" Title="My Game" Controls="None" />""");
        var core = Path.Combine(engine, "Packages", "fluxion.core", New);
        Write(core, "buildTransitive/Game.props", "<Project><ItemGroup><Using Include=\"System.Numerics\" /><Using Include=\"Made.Time.Timer\" Alias=\"Timer\" /></ItemGroup></Project>");
        var folder = Directory.CreateDirectory(Path.Combine(core, "lib", "net10.0")).FullName;
        var code = CSharpSyntaxTree.ParseText("""
            namespace Made.Drawing
            {
                public class Sprite { public int Color { get; set; } public virtual int Width => 1; public Sprite? Shadow; public static int Largest; public void Show() { } }
                public class Lantern : Sprite { public int Tint; }
                public struct Look { public int Color; }
                public sealed class Picture { public int Size { get; set; } }
            }
            namespace Made.Time { public sealed class Timer; }
            """);
        var made = CSharpCompilation.Create("Made.Drawing", [code], [MetadataReference.CreateFromFile(Path.Combine(Path.GetDirectoryName(typeof(object).Assembly.Location)!, "System.Runtime.dll")),
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)).Emit(Path.Combine(folder, "Made.Drawing.dll"));
        if (!made.Success) throw new InvalidOperationException(string.Join('\n', made.Diagnostics));
        return engine;
    }
}

/// <summary>A step made of a few lines.</summary>
internal sealed class Step(Action<UpgradeJob> run, string version = Trial.New, string title = "A change") : UpgradeStep(version, title, "As it should have been.")
{
    public override void Run(UpgradeJob job) => run(job);
}
