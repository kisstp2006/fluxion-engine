// SPDX-License-Identifier: MIT OR Apache-2.0
// Projects as older engines made them, which go on being built and changed: they name their engine by the folder of its source.
using Fluxion.Core.Project;

internal static partial class Program
{
    /// <summary>Makes an older project of a new one that is built with the engine's source.</summary>
    private static void MakeOlder(string folder, ProjectCatalog catalog)
    {
        foreach (var unknown in (string[])[EngineFolders.LocalProps, EngineFolders.BuildTargets]) File.Delete(Path.Combine(folder, unknown));
        var solution = Directory.GetFiles(folder, "*.Source.slnx").Single();
        File.Move(solution, solution.Replace(".Source.", "."), overwrite: true);
        File.WriteAllText(Path.Combine(folder, EngineFolders.BuildProps), $"""
            <Project>
              <PropertyGroup>
                <FluxionProjectRoot>$(MSBuildThisFileDirectory)</FluxionProjectRoot>
                <FluxionEngine Condition="'$(FluxionEngine)' == ''">{EngineFolders.NameFor(folder, catalog.EngineFolder)}</FluxionEngine>
                <FluxionEngine>$([MSBuild]::EnsureTrailingSlash($(FluxionEngine)))</FluxionEngine>
              </PropertyGroup>
              <Import Project="$(FluxionEngine)Fluxion.props" />
            </Project>

            """);
        var plugins = Path.Combine(folder, ProjectTemplate.PluginsProject);
        var text = File.ReadAllText(plugins).Replace($"    {ProjectModules.ReferenceTo("Fluxion.Core")}\n", "");
        foreach (var module in catalog.Modules) text = text.Replace(ProjectModules.ReferenceTo(module.Package).ToString(), $"<ProjectReference Include=\"$(FluxionEngine){module.Project}\" />");
        File.WriteAllText(plugins, text);
    }
}
