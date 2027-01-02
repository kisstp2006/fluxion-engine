using System.Text.Json;
using Fluxion.Editor.Api;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace {{Namespace}}.Editor;

/// <summary>The plugin. What it gives is marked by attributes, as the panel below; its texts are in <c>words</c>.</summary>
[EditorPlugin("{{PluginId}}", Title = {{TitleLiteral}}, Version = "1.0.0")]
public sealed class {{Namespace}}Editor : EditorPlugin;

/// <summary>Lists the objects of the open scene by name. A click selects one, and the button numbers the names of the selected ones.</summary>
[Panel("names", Icon = "List", Home = DockHome.Right)]
public sealed class NamesPanel(IDocuments documents) : Panel
{
    private const string Name = "name", Objects = "objects";

    public override void Draw(PanelUi ui)
    {
        if (documents.LastScene is not { } scene)
        {
            using (ui.Column(padding: 12)) ui.Paragraph(Say("no-scene"));
            return;
        }
        using (ui.Bar())
            if (ui.Tool("number", "Plus", Say("number"), enabled: scene.Selection.Entities.Count > 0, tip: Say("number.tip"))) Number(scene);

        var things = scene.File.Entities.Where(thing => thing.Name is not null).OrderBy(thing => thing.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        foreach (var index in ui.Rows(Objects, things.Length))
        {
            var thing = things[index];
            using var row = ui.ListRow($"{thing.Key}", scene.Selection.Contains(thing.Key));
            ui.Text(thing.Name!);
            if (row.Clicked) scene.Selection.Set(thing.Key);
        }
    }

    /// <summary><c>Lamp</c> and <c>Lamp 7</c> become <c>Lamp 1</c> and <c>Lamp 2</c>, in the order they were selected: one step to undo.</summary>
    private void Number(ISceneDocument scene)
    {
        using var edit = scene.Edit(Say("number"));
        var number = 0;
        foreach (var thing in scene.Selection.Entities)
            if (scene.File.Find(thing)?.Name is { } name)
                edit.Set(thing, Name, JsonSerializer.Serialize($"{name.TrimEnd([.. "0123456789 "])} {++number}"));
        edit.Commit();
    }

    private string Say(string word) => Shell.Words[$"{{PluginId}}.names.{word}"];
}
