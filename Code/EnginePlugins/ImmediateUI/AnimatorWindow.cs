// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Animators;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Gui;

namespace Fluxion.Plugins.ImmediateUI;

using Gui = Fluxion.Gui.Gui;

/// <summary>The animators of the running world as they play, read only: each by its entity; for the one picked, each
/// layer's state, how far through it, the transition it is in and how far that has gone, and every parameter's
/// value.</summary>
public sealed class AnimatorWindow : ToolWindow
{
    private const float ListWidth = 140;
    private static readonly Vector4 TransitionColor = new(0.55f, 0.8f, 1, 1);
    private static readonly string[] KindNames = ["float", "int", "bool", "trigger"];
    private int _picked = -1;

    public override string Title => "Animators";
    public override string Icon => Icons.Film;
    protected internal override Vector2 FirstPlace => new(520, 460);
    protected internal override Vector2 FirstSize => new(460, 420);

    protected internal override void DrawContents(GameApplication application)
    {
        if (application.State?.World is not { } world || !world.TryGetModule<AnimatorWorld>(out var animators))
        {
            Gui.TextUnformatted("No animator plays.");
            return;
        }
        if (Gui.BeginChild("animators", new Vector2(ListWidth, 0), border: true))
        {
            for (var slot = 0; slot < animators.Count; slot++)
            {
                if (animators.At(slot) is not { } listed) continue;
                // The first, until one is picked.
                if (animators.At(_picked) == null) _picked = slot;
                var name = world.Tree.NameOf(listed.Entity) ?? listed.Entity.ToString();
                if (Gui.Selectable($"{name}##{slot}", _picked == slot)) _picked = slot;
            }
        }
        Gui.EndChild();
        Gui.SameLine();
        if (Gui.BeginChild("picked", Vector2.Zero, border: true))
        {
            if (animators.At(_picked) is { } instance) DrawAnimator(instance);
            else Gui.TextUnformatted("Pick an animator.");
        }
        Gui.EndChild();
    }

    private static void DrawAnimator(AnimatorInstance instance)
    {
        var graph = instance.Graph;
        Gui.TextUnformatted(instance.Controller.Name.Length > 0 ? instance.Controller.Name : instance.Controller.Source);
        if (instance.Controller.IsOverride) Gui.TextUnformatted($"overrides {instance.Controller.Base}");
        Gui.Separator();
        for (var layer = 0; layer < instance.LayerCount; layer++)
        {
            var place = new AnimatorLayer(layer);
            var held = graph.Layers[layer];
            Gui.Text($"{held.Name}: weight {instance.LayerWeight(place):F2}{(held.SyncedTo >= 0 ? ", synced" : "")}");
            var current = instance.CurrentState(place);
            if (current.IsNone)
            {
                Gui.TextUnformatted("  not started");
                continue;
            }
            Gui.ProgressBar(current.NormalizedTime - MathF.Floor(current.NormalizedTime), new Vector2(-1, 0),
                            $"{current.Path}  {current.NormalizedTime:F2}  ({current.Length:F2} s)");
            if (!instance.IsInTransition(place)) continue;
            var next = instance.NextState(place);
            Gui.TextColored(TransitionColor, $"  to {next.Path}, {next.NormalizedTime:F2}");
            Gui.ProgressBar(instance.TransitionProgress(place), new Vector2(-1, 0), "transition");
        }
        Gui.Separator();
        if (!Gui.BeginTable("parameters", 3, GuiTableFlags.Borders | GuiTableFlags.RowBg)) return;
        Gui.TableSetupColumn("Parameter");
        Gui.TableSetupColumn("Kind");
        Gui.TableSetupColumn("Value");
        Gui.TableHeadersRow();
        for (var parameter = 0; parameter < graph.Parameters.Length; parameter++)
        {
            var held = graph.Parameters[parameter];
            Gui.TableNextRow();
            Gui.TableNextColumn();
            Gui.TextUnformatted(held.Name);
            Gui.TableNextColumn();
            Gui.TextUnformatted(KindNames[(int)held.Kind]);
            Gui.TableNextColumn();
            var value = instance.ValueAt(parameter);
            Gui.TextUnformatted(held.Kind switch
            {
                AnimatorParameterKind.Float => value.ToString("F3"),
                AnimatorParameterKind.Int => ((int)value).ToString(),
                _ => value != 0 ? "on" : "off",
            });
        }
        Gui.EndTable();
    }
}
