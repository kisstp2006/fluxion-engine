using Fluxion.Editor.Api;
using Fluxion.Plugins.Kernel;
using Fluxion.Workbench;
using Fluxion.Workbench.Docking;
using Fluxion.Workbench.Interface;

namespace {{Namespace}}.Editor;

/// <summary>The half of the plugin that runs in the editor. What it gives is marked by attributes, as the panel below; its texts are in <c>words</c>.</summary>
[EditorPlugin("{{PluginId}}", Title = {{TitleLiteral}}, Version = "1.0.0")]
public sealed class {{Namespace}}Editor : EditorPlugin;

/// <summary>Lists the objects of the open scene that turn. A click selects one, and the button has the selected ones turn.</summary>
[Panel("turning", Icon = "Refresh", Home = DockHome.Right)]
public sealed class TurningPanel(IDocuments documents) : Panel
{
    private const string Turning = "{{Namespace}}.Turning", Objects = "objects";

    public override void Draw(PanelUi ui)
    {
        if (documents.LastScene is not { } scene)
        {
            using (ui.Column(padding: 12)) ui.Paragraph(Say("no-scene"));
            return;
        }
        using (ui.Bar())
            if (ui.Tool("turn", "Plus", Say("turn"), enabled: Still(scene).Any(), tip: Say("turn.tip"))) Turn(scene);

        var turning = scene.File.Entities.Where(thing => thing.Parts.Contains(Turning)).ToArray();
        foreach (var index in ui.Rows(Objects, turning.Length))
        {
            var thing = turning[index];
            using var row = ui.ListRow($"{thing.Key}", scene.Selection.Contains(thing.Key));
            ui.Text(thing.Name ?? Say("unnamed"));
            if (row.Clicked) scene.Selection.Set(thing.Key);
        }
    }

    /// <summary>The selected objects that do not turn yet.</summary>
    private static IEnumerable<Guid> Still(ISceneDocument scene) =>
        scene.Selection.Entities.Where(thing => scene.File.Find(thing) is { } text && !text.Parts.Contains(Turning));

    /// <summary>One step to undo, however many objects are selected.</summary>
    private void Turn(ISceneDocument scene)
    {
        using var edit = scene.Edit(Say("turn"));
        foreach (var thing in Still(scene).ToArray()) edit.Set(thing, Turning, "{}");
        edit.Commit();
    }

    private string Say(string word) => Shell.Words[$"{{PluginId}}.turning.{word}"];
}
