// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;

namespace Fluxion.Core.Project;

/// <summary>A new game's folder: the project file, a main scene, the game's program and its plugins as two C# projects
/// in one solution, and a <c>Directory.Build.props</c> that brings in the engine's <c>Fluxion.props</c>.
/// <code>
/// Meadow/
///   project.fluxion          the project: its name, main scene, plugins and settings
///   Meadow.slnx
///   Directory.Build.props    imports the engine's Fluxion.props
///   .gitignore
///   scenes/main.json         the main scene, and its .uid
///   Game/Game.csproj         the program: Program.cs, MainState.cs
///   Plugins/Plugins.csproj   a folder for each plugin, its namespace Meadow.Plugins.&lt;Folder&gt;
/// </code></summary>
public static class ProjectTemplate
{
    public const string GameFolder = "Game";
    public const string PluginsFolder = "Plugins";
    public const string MainScenePath = "scenes/main.json";

    /// <summary>Writes a new game called <paramref name="name"/>, a C# name such as <c>Meadow</c>, into
    /// <paramref name="folder"/>, which is new or empty, building against the engine at <paramref name="engineFolder"/>.
    /// Gives the files written, relative to the folder.</summary>
    public static IReadOnlyList<string> Create(string folder, string name, string engineFolder)
    {
        if (!IsName(name)) throw new ArgumentException($"\"{name}\" is no name for a game: a letter, then letters, digits or _", nameof(name));
        folder = Path.GetFullPath(folder);
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            throw new IOException($"{folder} is not empty: a new game goes in a new or empty folder");
        engineFolder = Path.GetFullPath(engineFolder);
        if (!File.Exists(Path.Combine(engineFolder, "Fluxion.props"))) throw new DirectoryNotFoundException($"{engineFolder} has no Fluxion.props: it is not the engine's folder");
        if (!engineFolder.EndsWith(Path.DirectorySeparatorChar)) engineFolder += Path.DirectorySeparatorChar;

        var sceneId = new AssetId(EntityTree.NewUuid());
        var files = new List<(string Path, string Text)>
        {
            (ProjectFile.FileName, $$"""
                {
                  "fluxion_project": {{ProjectFile.Version}},
                  "application": { "name": "{{name}}", "main_scene": "{{sceneId}}" },
                  "plugins": { "enabled": [] }
                }

                """),
            (name + ".slnx", $"""
                <Solution>
                  <Project Path="{GameFolder}/{GameFolder}.csproj" />
                  <Project Path="{PluginsFolder}/{PluginsFolder}.csproj" />
                </Solution>

                """),
            ("Directory.Build.props", $"""
                <Project>
                  <!-- The engine this game builds against, and what its projects share. -->
                  <PropertyGroup>
                    <FluxionProjectRoot>$(MSBuildThisFileDirectory)</FluxionProjectRoot>
                    <FluxionEngine Condition="'$(FluxionEngine)' == ''">{engineFolder}</FluxionEngine>
                  </PropertyGroup>
                  <Import Project="$(FluxionEngine)Fluxion.props" />
                </Project>

                """),
            (".gitignore", """
                bin/
                obj/
                .vs/
                *.user
                .fluxion/secrets.json

                """),
            (MainScenePath, $$"""
                { "{{Scene.Header}}": {{Scene.Version}}, "entities": [] }

                """),
            (MainScenePath + AssetDatabase.UidExtension, sceneId + "\n"),
            ($"{GameFolder}/{GameFolder}.csproj", $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <RootNamespace>{name}</RootNamespace>
                    <AssemblyName>{name}</AssemblyName>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="../{PluginsFolder}/{PluginsFolder}.csproj" />
                    <!-- Every asset of the project, as a GameAssets constant by its id. -->
                    <AdditionalFiles Include="$(FluxionProjectRoot)**/*.uid" Exclude="$(FluxionProjectRoot)**/bin/**;$(FluxionProjectRoot)**/obj/**" />
                    <!-- Every animator controller, its parameters, layers and states as GameAnimators constants. -->
                    <AdditionalFiles Include="$(FluxionProjectRoot)**/*.animator" Exclude="$(FluxionProjectRoot)**/bin/**;$(FluxionProjectRoot)**/obj/**" />
                  </ItemGroup>
                </Project>

                """),
            ($"{GameFolder}/Program.cs", $"""
                // The game's start: its window, the plugins the project turns on, and the main scene.
                using {name};

                using var application = new GameApplication(GameApplicationOptions.FromArguments(args, new() {"{"} Title = "{name}" {"}"}));
                application.SetState(new MainState());
                application.Run();

                """),
            ($"{GameFolder}/MainState.cs", $$"""
                namespace {{name}};

                /// <summary>The state the game starts in: the project's main scene.</summary>
                public sealed class MainState : GameState
                {
                    protected override void OnActivated()
                    {
                        if (Application.MainScene is { } scene) LoadScene(scene);
                    }
                }

                """),
            ($"{PluginsFolder}/{PluginsFolder}.csproj", $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <!-- The game's plugins: a folder each, its namespace {name}.{PluginsFolder}.<Folder>, which project.fluxion turns on by the folder's name. -->
                  <PropertyGroup>
                    <RootNamespace>{name}.{PluginsFolder}</RootNamespace>
                    <AssemblyName>{name}.{PluginsFolder}</AssemblyName>
                  </PropertyGroup>
                </Project>

                """),
        };
        foreach (var (path, text) in files)
        {
            var full = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text.ReplaceLineEndings("\n"), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        return [.. files.Select(file => file.Path)];
    }

    /// <summary>Whether <paramref name="name"/> can name a game's namespace and program.</summary>
    public static bool IsName(string name) =>
        name.Length > 0 && char.IsAsciiLetter(name[0]) && name.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '_');
}
