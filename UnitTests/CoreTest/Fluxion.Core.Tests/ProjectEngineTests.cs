// SPDX-License-Identifier: MIT OR Apache-2.0
// A project that names an older engine is made to name another, and keeps every byte that is its own.
using System.Text;
using Fluxion.Core.Project;

internal static partial class Program
{
    private static void ProjectsNameAnotherEngine()
    {
        const string Core = "Code/Engine/Core/Fluxion.Core.csproj", Source = "Code/Engine/Core/World/World.cs", Gone = "Code/Engine/Gone/Fluxion.Gone.csproj";
        var folder = NewFolder("names an engine");
        string At(string path) => Path.GetFullPath(Path.Combine(folder, path));
        void Write(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(At(path))!);
            File.WriteAllText(At(path), text);
        }
        string Read(string path) => Encoding.UTF8.GetString(File.ReadAllBytes(At(path)));
        foreach (var engine in (string[])["older", "newer"])
            foreach (var file in (string[])["Fluxion.props", Core, Source]) Write($"{engine}/{file}", "<Project/>");
        Write("older/" + Gone, "<Project/>");
        Write("older/Code/Engine/Core/obj/Made.cs", "");
        File.SetLastWriteTime(At("older/" + Source), new DateTime(2026, 5, 4));
        File.SetLastWriteTime(At("newer/" + Source), new DateTime(2026, 6, 7));
        Check(ProjectEngine.LastChanged(At("older")) == new DateTime(2026, 5, 4) && ProjectEngine.LastChanged(At("newer")) > ProjectEngine.LastChanged(At("older")), "which is older is told by its sources, not by what was built");
        Check(ProjectEngine.LastChanged(At("none")) is null, "one that is not there never changed");

        // As a new project has it, and as a person wrote it.
        const string Props = "Directory.Build.props", Solution = "Game.slnx";
        foreach (var (what, named, end) in ((string, string, string)[])[("from the project's folder", "$(MSBuildThisFileDirectory)../older", "\n"), ("with Windows' lines", " $(msbuildthisfiledirectory)..\\older\\ ", "\r\n"), ("whole", At("older"), "\n")])
        {
            var before = ("\uFEFF<Project>\n  <!-- <FluxionEngine>ő</FluxionEngine> -->\n  <PropertyGroup>\n    <FluxionEngine Condition=\"'$(FluxionEngine)' == ''\">" + named
                          + "</FluxionEngine>\n    <FluxionEngine>$([MSBuild]::EnsureTrailingSlash($(FluxionEngine)))</FluxionEngine>\n  </PropertyGroup>\n</Project>\n").ReplaceLineEndings(end);
            var listed = $"<Solution>\n  <Project Path=\"Game/Game.csproj\" />\n  <Folder Name=\"/Fluxion/\">\n    <Project Path=\"../older/{Core}\"><BuildType Project=\"Release\" /></Project>\n    <Project Path='../older/{Gone}' />\n    <Project Path=\"../long gone/{Core}\" />\n    <Project Path=\"../library/Code/Its/Own.csproj\" />\n  </Folder>\n</Solution>\n".ReplaceLineEndings(end);
            Write("game/" + Props, before);
            File.WriteAllBytes(At("game/" + Props), Encoding.UTF8.GetBytes(before));
            Write("game/" + Solution, listed);
            Check(ProjectEngine.Of(At("game")) is { IsThere: true } older && older.Is(At("older") + "/") && !older.Is(At("newer")), "an engine named " + what);
            Check(ProjectEngine.Of(At("game"))!.ChangeTo(At("newer")).Select(Path.GetFileName).SequenceEqual([Props, Solution]), "both files are changed");
            Check(Read("game/" + Props) == before.Replace(named, "$(MSBuildThisFileDirectory)../newer"), $"the name alone is another, {what}: {Read("game/" + Props)}");
            Check(Read("game/" + Solution) == listed.Replace("../older/" + Core, "../newer/" + Core).Replace("../long gone/", "../newer/").Replace($"    <Project Path='../older/{Gone}' />{end}", ""), "the solution lists the other's projects, without one it has not: " + Read("game/" + Solution));
            Check(ProjectEngine.Of(At("game")) is { } newer && newer.Is(At("newer")), "and that is the engine from then on");
        }

        Write("game/" + Props, "<Project><PropertyGroup><FluxionEngine>$(FLUXION_ENGINE)</FluxionEngine></PropertyGroup></Project>");
        Check(ProjectEngine.Of(At("game")) is null && ProjectEngine.Of(At("newer")) is null, "one that names none by its folder");
        Write("game/" + Props, "<Project><PropertyGroup><FluxionEngine>../moved</FluxionEngine></PropertyGroup></Project>");
        Check(ProjectEngine.Of(At("game")) is { IsThere: false }, "one that is not there any more");
        Write("game/" + Solution, "<Solution>");
        Check(Throws<InvalidDataException>(() => ProjectEngine.Of(At("game"))!.ChangeTo(At("newer"))) && Read("game/" + Props).Contains("../moved"), "a file that cannot be read leaves all as it was");
    }
}
