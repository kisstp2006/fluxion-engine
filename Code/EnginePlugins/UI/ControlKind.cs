// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.RendererCore.UI;
using GameColor = Fluxion.Core.Graphics.Color;

namespace Fluxion.Plugins.UI;

/// <summary>The directions a control uses itself while it has the focus, instead of handing the focus on.</summary>
[Flags]
public enum ControlDirections : byte { None = 0, Horizontal = 1, Vertical = 2, Both = Horizontal | Vertical }

/// <summary>A kind of control that a plugin or a game adds to the interface's own: see <see cref="ControlKind{T}"/>.</summary>
public abstract class ControlKind
{
    private protected ControlKind() { }

    /// <summary>The component that makes a control of this kind.</summary>
    internal abstract Type Component { get; }

    /// <summary>Its type in a theme's file.</summary>
    public virtual string Role => Component.Name;

    /// <summary>What it looks like where no theme says more: one of <see cref="Fluxion.RendererCore.UI.Look"/>.</summary>
    public virtual byte Look => Fluxion.RendererCore.UI.Look.Default;

    /// <summary>Whether it is pressed, and reached by the keys and a gamepad.</summary>
    public virtual bool TakesInput => true;

    internal abstract bool IsOn(Entity entity);
    internal abstract bool Disabled(Entity entity);
    internal abstract bool Selected(Entity entity);
    internal abstract ControlDirections DirectionsOf(Entity entity);
    internal abstract void DrawOn(in ControlDrawing drawing);
    internal abstract void HearOn(in ControlInput input);
}

/// <summary>A kind of control: what the component <typeparamref name="T"/> makes of the <see cref="Control"/> it is on. Its place, background,
/// tooltip, theme and children are as every control's; the kind says what is inside its box and what it does when it is used.
/// <code>
/// [Component(SnakeCaseFields = true)]
/// public struct Dial { public float Value; [Message] public readonly record struct Turned(float Value); }
///
/// public sealed class DialKind : ControlKind&lt;Dial&gt;
/// {
///     protected override void Draw(in ControlDrawing drawing, ref Dial dial) { … drawing.Ui.Empty(…); }
///     protected override void Hear(in ControlInput input, ref Dial dial) { if (input.Clicked) … }
/// }
///
/// public sealed class Dials : GameService
/// {
///     public Dials(UserInterface userInterface) =&gt; userInterface.AddControl(new DialKind());
/// }
/// </code></summary>
public abstract class ControlKind<T> : ControlKind where T : unmanaged
{
    /// <summary>Whether it takes no input now, and shows so.</summary>
    protected virtual bool IsDisabled(in T control) => false;

    /// <summary>Whether it shows as pressed though nobody presses it, as a ticked box does.</summary>
    protected virtual bool IsSelected(in T control) => false;

    protected virtual ControlDirections KeysItUses(in T control) => ControlDirections.None;

    /// <summary>Declares what is inside its box, under its children. It runs each frame, and twice in one in a tool's picture.</summary>
    protected virtual void Draw(in ControlDrawing drawing, ref T control) { }

    /// <summary>Hears what was done to it, in the frames in which it is pointed at, pressed or has the focus.</summary>
    protected virtual void Hear(in ControlInput input, ref T control) { }

    internal sealed override Type Component => typeof(T);
    internal sealed override bool IsOn(Entity entity) => entity.Has<T>();
    internal sealed override bool Disabled(Entity entity) => IsDisabled(in entity.Get<T>().Value);
    internal sealed override bool Selected(Entity entity) => IsSelected(in entity.Get<T>().Value);
    internal sealed override ControlDirections DirectionsOf(Entity entity) => KeysItUses(in entity.Get<T>().Value);
    internal sealed override void DrawOn(in ControlDrawing drawing) => Draw(in drawing, ref drawing.Entity.Get<T>().Value);
    internal sealed override void HearOn(in ControlInput input) => Hear(in input, ref input.Entity.Get<T>().Value);
}

/// <summary>What a kind of control draws itself with. Its box is open on <see cref="Ui"/>: what is declared is inside.</summary>
public readonly ref struct ControlDrawing
{
    private readonly ControlTree _tree;
    private readonly string _theme;

    internal ControlDrawing(ControlTree tree, string theme, Ui ui, Entity entity, in TextStyle text, byte state, float seconds, Vector2 size)
    {
        (_tree, _theme) = (tree, theme);
        (Ui, Entity, Text, State, Seconds, Size) = (ui, entity, text, state, seconds, size);
    }

    public Ui Ui { get; }
    public Entity Entity { get; }
    /// <summary>The letters as the theme and the control's own <see cref="ThemeOverride"/> have them.</summary>
    public TextStyle Text { get; }
    /// <summary>One of <see cref="Fluxion.RendererCore.UI.State"/>.</summary>
    public byte State { get; }
    /// <summary>The seconds since the last frame.</summary>
    public float Seconds { get; }
    /// <summary>How large its box was in the last frame, in the interface's own lengths; nought in its first.</summary>
    public Vector2 Size { get; }

    /// <summary>The background that the theme gives a part of the control, a type of its own in the theme's file; <paramref name="otherwise"/>
    /// where it gives none.</summary>
    public GameColor ColorOf(string part, GameColor otherwise) => _tree.PartColor(Entity, _theme, part, State) ?? otherwise;
}

/// <summary>What was done to a kind of control in this frame.</summary>
public readonly ref struct ControlInput
{
    internal ControlInput(Ui ui, Entity entity, bool clicked, bool held, bool wasHeld, bool focused, Vector2 pointer)
    {
        (Ui, Entity, Clicked, Held, Focused, Pointer) = (ui, entity, clicked, held, focused, pointer);
        (Pressed, Released) = (held && !wasHeld, !held && wasHeld);
    }

    public Ui Ui { get; }
    public Entity Entity { get; }
    /// <summary>It was pressed and let go over it, or accepted with the keys or a gamepad.</summary>
    public bool Clicked { get; }
    public bool Held { get; }
    /// <summary>It began to be held.</summary>
    public bool Pressed { get; }
    /// <summary>It is no longer held, wherever the pointer is.</summary>
    public bool Released { get; }
    public bool Focused { get; }
    /// <summary>Where the pointer is in its box: nought at its top left and one at its bottom right, and beyond them outside.</summary>
    public Vector2 Pointer { get; }

    /// <summary>The direction pressed while it has the focus, right and down being one: see <c>KeysItUses</c>.</summary>
    public Vector2 Step => !Focused ? default : Ui.Stepped() switch
    {
        Way.LeftWay => -Vector2.UnitX, Way.RightWay => Vector2.UnitX, Way.Up => -Vector2.UnitY, Way.Down => Vector2.UnitY, _ => default,
    };
}
