// SPDX-License-Identifier: MIT OR Apache-2.0
// A project that began with nothing gets plugins later, as if it had been made with them, and keeps every byte that is its own.
using System.Text;
using System.Xml.Linq;
using Fluxion.Core.Project;

internal static partial class Program
{
    /// <summary>A starter that is none of the engine's, as a plugin of the editor has it beside its card.</summary>
    private static void StarterOfAnother()
    {
        var starter = NewFolder("racing");
        Directory.CreateDirectory(Path.Combine(starter, "tracks"));
        File.WriteAllText(Path.Combine(starter, "template.xml"), """<Template Name="Racing" Description="A car on a track" Group="Games" Order="1" Title="My Race" Controls="Arrows: drive" />""");
        File.WriteAllText(Path.Combine(starter, "tracks", "one.txt.tpl"), "{{Namespace}}");
        var folder = NewFolder("race");
        ProjectTemplate.Plan(new ProjectCatalog(EngineFolder()), folder, "Fast Cars", starter).Create();
        Check(File.ReadAllText(Path.Combine(folder, "tracks", "one.txt")).Trim() == "FastCars" && File.Exists(Path.Combine(folder, ProjectTemplate.GameProject)) && !File.Exists(Path.Combine(folder, "template.xml")),
            "a project begins from the files of another starter, with those that all have");

        // A third one takes from that, which lies beside it, and from one of the engine's.
        var night = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(starter)!, "night")).FullName;
        File.WriteAllText(Path.Combine(night, "template.xml"), """<Template Name="Night" Description="A dark room" Group="Games" Order="1" Title="Night" Controls="Keys: walk" Requires="Renderer3D,Physics3D,Audio,UI" Shares="racing,room" />""");
        File.WriteAllText(Path.Combine(night, "template.settings.json"), """{ "display": { "width": 640, "height": 360 } }""");
        Directory.CreateDirectory(Path.Combine(night, "scenes"));
        File.WriteAllText(Path.Combine(night, "scenes", "main.json.tpl"), """{ "{{SceneHeader}}": {{SceneVersion}}, "entities": [] }""");
        folder = NewFolder("night game");
        ProjectTemplate.Plan(new ProjectCatalog(EngineFolder()), folder, "Night", night).Create();
        Check(File.Exists(Path.Combine(folder, "tracks", "one.txt")) && File.Exists(Path.Combine(folder, "Assets", "Oak.mat3d")) && !File.ReadAllText(Path.Combine(folder, ProjectTemplate.MainScenePath)).Contains("Player"),
            "a starter shares the files of one beside it and of one of the engine's, and its own go before them");
        var said = File.ReadAllText(Path.Combine(folder, ProjectFile.FileName));
        Check(said.Contains("walk_forward") && said.Contains("\"width\": 640") && !said.Contains("1280"),
            "it shares their settings too, and its own go before them");

        // One may have the very name of the engine's that it takes from.
        var room = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(starter)!, "room")).FullName;
        File.WriteAllText(Path.Combine(room, "template.xml"), File.ReadAllText(Path.Combine(night, "template.xml")).Replace("racing,room", "room"));
        folder = NewFolder("other room");
        ProjectTemplate.Plan(new ProjectCatalog(EngineFolder()), folder, "Room", room).Create();
        Check(File.Exists(Path.Combine(folder, "Assets", "Oak.mat3d")), "a starter shares the files of the engine's that has the same name");
    }

    /// <param name="isOlder">Whether the projects name their engine by its folder, as they did once, and not by its number.</param>
    private static void PluginsForProjects(bool isOlder)
    {
        var catalog = new ProjectCatalog(EngineFolder());
        var (kind, reference, listing) = isOlder ? ("older ", "ProjectReference", "Later.slnx") : ("", "PackageReference", "Later.Source.slnx");
        string Make(string name, params string[] modules)
        {
            var folder = NewFolder(kind + name);
            ProjectTemplate.Plan(catalog, folder, "Later", "empty", modules).Create();
            if (isOlder) MakeOlder(folder, catalog);
            return folder;
        }
        static string[] Named(string file, string element, string attribute) => [.. XDocument.Load(file).Descendants(element).Select(each => (string)each.Attribute(attribute)!).Order(StringComparer.Ordinal)];

        // Of the kinds of lines and marks that editors for code leave behind.
        foreach (var (mark, end) in ((string, string)[])[("", "\n"), ("\uFEFF", "\r\n")])
        {
            var (from, whole) = (Make("with-nothing"), Make("with-plugins", "Navigation", "UI"));
            var (project, solution) = (Path.Combine(from, ProjectTemplate.PluginsProject), Path.Combine(from, "Later.slnx"));
            foreach (var file in (string[])[project, solution])
                File.WriteAllBytes(file, Encoding.UTF8.GetBytes(mark + File.ReadAllText(file).Replace("\n", "\n<!-- ő > -->\n").Replace("\n", end)));
            var before = File.ReadAllBytes(project);

            var found = ProjectModules.For(from, ["Navigation", "UI"]);
            Check(found.Plugins.SequenceEqual(["Physics3D", "Navigation", "UI"]) && found.Files.Count == 2, "what it needs, and what that needs before it: " + string.Join(' ', found.Plugins));
            Check(File.ReadAllBytes(project).AsSpan().SequenceEqual(before) && found.Files[0].Before.AsSpan().SequenceEqual(before), "nothing is written by asking");
            foreach (var file in found.Files) File.WriteAllBytes(file.Path, file.After);
            Check(Named(project, reference, "Include").SequenceEqual(Named(Path.Combine(whole, ProjectTemplate.PluginsProject), reference, "Include")), "the same plugins as one made with them: " + File.ReadAllText(project));
            Check(Named(Path.Combine(from, listing), "Project", "Path").SequenceEqual(Named(Path.Combine(whole, listing), "Project", "Path")), "and the same solution");
            var now = File.ReadAllBytes(project);
            Check(Encoding.UTF8.GetString(now).StartsWith(mark + "<Project") && Encoding.UTF8.GetString(now).Split("<!-- ő > -->" + end).Length == Encoding.UTF8.GetString(before).Split("<!-- ő > -->" + end).Length, "comments and ends of lines stay");
            Check(ProjectModules.For(from, ["UI", "Navigation"]).Files.Count == 0, "a second time there is nothing to do");
            var less = ProjectModules.Without(from, "Navigation", ["Physics3D", "Navigation", "UI"]);
            Check(less.Plugins.SequenceEqual(["Navigation"]) && less.Files[0].Path == project && less.Files.Count == (isOlder ? 1 : 2), "one plugin less is one line less: " + string.Join(' ', less.Plugins));
            foreach (var file in less.Files) File.WriteAllBytes(file.Path, file.After);
            Check(!File.ReadAllText(project).Contains("Navigation") && ProjectModules.For(from, ["Physics3D", "UI"]).Files.Count == 0 && ProjectModules.For(from, ["Navigation"]).Files[0].After.Length == now.Length, "only its own line goes");
            Check(ProjectModules.Without(from, "Physics3D", ["Physics3D", "Navigation", "UI"]).Plugins.SequenceEqual(["Physics3D", "Navigation"]), "what needs it goes too");
            foreach (var file in ProjectModules.For(from, ["Navigation"]).Files) File.WriteAllBytes(file.Path, file.After);
            Check(ProjectModules.For(from, ["Audio"]) is { Files: [{ Path: var one }, ..] } && one == project, "one more");
            Check(ProjectModules.For(from, ["Audio"]).Plugins is ["Audio"] && ProjectModules.For(from, ["Physics2D"]).Plugins is ["Physics2D"], "sound and 2D physics need nothing that draws");
        }

        // What is built into the game, whether its file turns it on or not.
        var built = Make("built", "Navigation");
        var into = ProjectModules.BuiltInto(built, catalog)!;
        Check(into.Named.SetEquals(["Navigation", "Physics3D"]) && !into.Lacking.Overlaps(["Navigation", "Physics3D"]) && into.Lacking.IsSupersetOf(["Audio", "UI", "XR"]), "built in: " + string.Join(' ', into.Named) + "; not: " + string.Join(' ', into.Lacking));
        var game = Path.Combine(built, ProjectTemplate.GameProject);
        File.WriteAllText(game, File.ReadAllText(game).Replace("</Project>", $"<ItemGroup>{(isOlder ? "<ProjectReference Include=\"$(FluxionEngine)Code\\EnginePlugins\\XR\\Fluxion.XRPlugin.csproj\" />" : ProjectModules.ReferenceTo("Fluxion.XRPlugin"))}</ItemGroup></Project>"));
        into = ProjectModules.BuiltInto(built, catalog)!;
        Check(into.Named.Contains("XR") && !into.Named.Contains("Renderer3D") && !into.Lacking.Contains("Renderer3D") && into.Lacking.Contains("Audio"), "one that the game itself names, and what comes with it: " + string.Join(' ', into.Named));

        // A group with a condition is let be, and a plugin that the game itself names is not named twice.
        var own = Make("own-groups");
        var plugins = Path.Combine(own, ProjectTemplate.PluginsProject);
        File.WriteAllText(plugins, "<Project>\n  <ItemGroup Condition=\"false\" />\n</Project>\n");
        Check(Encoding.UTF8.GetString(ProjectModules.For(own, ["UI"]).Files[0].After) is var text && XElement.Parse(text).Elements("ItemGroup").ToArray() is [{ HasAttributes: false } first, _] && first.Elements().Count() == 1, "a group of its own: " + text);
        // An element of several lines goes whole, and one that shares its line leaves the others. Both sorts are known in any project.
        foreach (var (written, left) in ((string, string)[])[
            ("<Project>\n  <ItemGroup>\n    <ProjectReference Include=\"$(FluxionEngine)Code/EnginePlugins/UI/Fluxion.Interface.csproj\">\n      <!-- </ProjectReference> -->\n      <Private>true</Private>\n    </ProjectReference >\n    <None Include=\"a\" />\n  </ItemGroup>\n</Project>", "<Project>\n  <ItemGroup>\n    <None Include=\"a\" />\n  </ItemGroup>\n</Project>"),
            ("<Project><ItemGroup><ProjectReference Include=\"$(FluxionEngine)Code\\EnginePlugins\\UI\\Fluxion.Interface.csproj\" /><None Include=\"a\" /></ItemGroup></Project>", "<Project><ItemGroup><None Include=\"a\" /></ItemGroup></Project>"),
            ("<Project>\n  <ItemGroup>\n    <PackageReference Include=\"fluxion.interface\" />\n    <PackageReference Include=\"Fluxion.InterfaceOfMine\" />\n  </ItemGroup>\n</Project>", "<Project>\n  <ItemGroup>\n    <PackageReference Include=\"Fluxion.InterfaceOfMine\" />\n  </ItemGroup>\n</Project>")])
        {
            File.WriteAllText(plugins, written);
            Check(Encoding.UTF8.GetString(ProjectModules.Without(own, "UI", ["UI"]).Files[0].After) is var rest && rest == left, "without it: " + rest);
        }
        // One of scenes and scripts alone has no C# projects to change.
        var plain = NewFolder(kind + "no-projects");
        Check(ProjectModules.BuiltInto(plain, catalog) is null, "without C# projects a game has all");
        File.WriteAllText(Path.Combine(plain, "project.fluxion"), "{ \"fluxion_project\": 2 }");
        Check(ProjectModules.For(plain, ["Navigation"], EngineFolder()) is { Files.Count: 0 } alone && alone.Plugins.SequenceEqual(["Physics3D", "Navigation"]), "a project without C# projects gets the plugins alone");
        using (var before = ProjectFile.FromText("{ \"fluxion_project\": 2 }"))
        using (var none = ProjectFile.FromText("{ \"fluxion_project\": 2, \"plugins\": { \"enabled\": [] } }"))
            Check(!before.NamesPlugins && none.NamesPlugins && before.EnabledPlugins.Count + none.EnabledPlugins.Count == 0, "to name no plugins is not to say that there are none");

        File.WriteAllText(plugins, "<Project");
        Check(Throws<InvalidDataException>(() => ProjectModules.For(own, ["UI"])), "a project that cannot be read");
        Check(Throws<ArgumentException>(() => ProjectModules.For(own, ["Nowhere"])), "a plugin that the engine has not");
    }
}
