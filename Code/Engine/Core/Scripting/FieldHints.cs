// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Scripting;

/// <summary>
/// What an inspector is told of a field beside its type and value. Put on a script's or a component's field (or
/// auto-property), each is copied by the generator into the field's <see cref="FieldHints"/>, made there as written,
/// with no reflection. Every hint of the engine derives from this; .NET's own designer attributes of
/// <c>System.ComponentModel</c> (<c>[Category]</c>, <c>[Description]</c>, <c>[DisplayName]</c>, <c>[ReadOnly(true)]</c> for one that is
/// shown and not changed, <c>[Browsable(false)]</c> for one that is not shown...) are copied too.
/// <code>
/// [Category("Combat"), Range(0, 100, Step = 1)]
/// public int Health = 100;
/// </code>
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public abstract class FieldHintAttribute : Attribute;

/// <summary>A number from <see cref="Minimum"/> to <see cref="Maximum"/>, in steps of <see cref="Step"/> when it is
/// more than nought: the inspector's slider.</summary>
public sealed class RangeAttribute(double minimum, double maximum) : FieldHintAttribute
{
    public double Minimum { get; } = minimum;
    public double Maximum { get; } = maximum;
    public double Step { get; set; }
}

/// <summary>From where to where a number usually is, where it may go beyond: the inspector's slider goes from
/// <see cref="Minimum"/> to <see cref="Maximum"/>, and any other can be typed.
/// <code>
/// [Usual(0, 20_000, IsCurved = true), Unit("lm")] public float Intensity = 800;
/// </code></summary>
public sealed class UsualAttribute(double minimum, double maximum) : FieldHintAttribute
{
    public double Minimum { get; } = minimum;
    public double Maximum { get; } = maximum;
    /// <summary>The slider is finer the nearer it is to the least, as for the strength of a light, of which twice as much looks
    /// like one step more.</summary>
    public bool IsCurved { get; set; }
}

/// <summary>Two numbers that say from where to where something may be, the least in X and the most in Y: they stand in one box, and neither
/// goes past the other.
/// <code>
/// [FromTo, Unit("s")] public Vector2 Wait = new(4, 9);
/// </code></summary>
public sealed class FromToAttribute : FieldHintAttribute;

/// <summary>The colour of a light, which may be given as how hot what glows so is: 2700 K for a bulb, 6500 K for daylight.</summary>
public sealed class KelvinAttribute : FieldHintAttribute;

/// <summary>Text written over several lines.</summary>
public sealed class MultilineAttribute : FieldHintAttribute;

/// <summary>The files an <see cref="Assets.AssetId"/> may be, by their endings: <c>[AssetFilter("png", "jpg")]</c>. A
/// <c>Handle&lt;T&gt;</c> is filtered by its type already. On a parameter, a graph and an editor offer those files to give it.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class AssetFilterAttribute(params string[] endings) : FieldHintAttribute
{
    public IReadOnlyList<string> Endings { get; } = endings;
}

/// <summary>What a text usually is, where it may be any other, as the name of something the game may add to: offered to choose from.
/// <code>
/// [Suggested("low", "medium", "high")] public string Quality = "";
/// </code></summary>
public sealed class SuggestedAttribute(params string[] values) : FieldHintAttribute
{
    public IReadOnlyList<string> Values { get; } = values;
}

/// <summary>What a number is measured in, shown beside it: <c>[Unit("m")]</c>. An angle is held in radians, and one in
/// <c>"°"</c> is shown in degrees, as is how fast something turns, in <c>"°/s"</c>; a <see cref="RangeAttribute"/> is always in
/// what the field holds.</summary>
public sealed class UnitAttribute(string unit) : FieldHintAttribute
{
    public string Unit { get; } = unit;
}

/// <summary>A field that means something only while another field of the same part has one of these values: it is not shown
/// while that has any other. A value is an enum's member by its name, or <c>"true"</c>.
/// <code>
/// [UsedWhen(nameof(Shape), nameof(ColliderShape3D.Sphere))] public float Radius = 0.5f;
/// </code></summary>
public sealed class UsedWhenAttribute(string field, params string[] values) : FieldHintAttribute
{
    public string Field { get; } = field;
    public IReadOnlyList<string> Values { get; } = values;
}

/// <summary>What the code works out by itself as the game runs, as whether a body stands on the floor: it is shown of a running game, never
/// to be changed there, and not in a scene, where it says nothing yet.
/// <code>
/// [Result] public int Jumps;
/// </code></summary>
public sealed class ResultAttribute : FieldHintAttribute;

/// <summary>A field that means something only where the thing has another part too, as how far the shadow of a sun reaches: it is not
/// shown without that part.
/// <code>
/// [UsedBeside(typeof(DirectionalLight3D))] public int Cascades = 4;
/// </code></summary>
public sealed class UsedBesideAttribute(Type part) : FieldHintAttribute
{
    public Type Part { get; } = part;
}

/// <summary>A field that another part of the same thing fills in, as a simple shape does the mesh that draws it: it is not shown beside that part, as what is
/// written there would not stay.
/// <code>
/// [UnusedBeside(typeof(PrimitiveMesh3D))] public Handle&lt;Mesh3D&gt; Mesh;
/// </code></summary>
public sealed class UnusedBesideAttribute(Type part) : FieldHintAttribute
{
    public Type Part { get; } = part;
}

/// <summary>On a whole number each bit of which is a layer: a tool shows it as the layers' names, as the project calls them
/// (<see cref="Project.LayerNames"/>), each to be ticked.
/// <code>
/// [LayersOf(LayerKind.Physics3D)] public uint StoppedBy = 1;
/// </code></summary>
public sealed class LayersOfAttribute(Project.LayerKind kind) : FieldHintAttribute
{
    public Project.LayerKind Kind { get; } = kind;
}

/// <summary>On an <see cref="World.Entity"/> field: only things with this part fit, a component or a script. The field stays free to
/// hold any other, and an editor offers those that fit. A <see cref="World.Component{T}"/> field says it by its type.
/// <code>
/// [PointsAt(typeof(Door))] public Entity Way;
/// </code></summary>
public sealed class PointsAtAttribute(Type part) : FieldHintAttribute
{
    public Type Part { get; } = part;
}

/// <summary>What a <see cref="HandleAttribute"/> field is, to whoever drags it in the scene rather than typing it.</summary>
public enum HandleShape
{
    /// <summary>From the middle to each side, along x, y and z.</summary>
    HalfSize,
    /// <summary>From side to side, along x, y and z.</summary>
    Size,
    /// <summary>From side to side along x alone.</summary>
    Width,
    /// <summary>From end to end along y alone.</summary>
    Height,
    Radius,
    /// <summary>A place in the entity's own space.</summary>
    Offset,
    /// <summary>A turn about the axis a 2D entity turns about, in radians.</summary>
    Angle,
    /// <summary>How far it reaches: a sphere's radius, a cone's or a camera's length along -z.</summary>
    Range,
    /// <summary>From the middle of a cone along -z to its edge, in radians.</summary>
    Cone,
    /// <summary>How high a camera sees along -z, from edge to edge, in radians.</summary>
    FieldOfView,
    Color,
}

/// <summary>A field dragged in the scene view: what the handle drawn for it does. Every handle is in the entity's own
/// space, so it moves, turns and grows with it.
/// <code>
/// [Handle(HandleShape.Radius)] public float Radius = 0.5f;
/// </code></summary>
public sealed class HandleAttribute(HandleShape shape) : FieldHintAttribute
{
    public HandleShape Shape { get; } = shape;
}

/// <summary>
/// The names a script, a component, a field of theirs, an enum's member, a message, or a method that scenes and graphs call had before it was
/// renamed, so that scenes and graphs saved with one still open. A former name is read and never written. A plugin's are the folders it had, by
/// which projects turned it on.
/// <code>
/// [FormerName("Game.OldDoor")]
/// public sealed class Door : Script { [FormerName("Speed")] public float OpeningSpeed = 1; }
/// </code>
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
public sealed class FormerNameAttribute(params string[] names) : Attribute
{
    public IReadOnlyList<string> Names { get; } = names;
}

/// <summary>The doc and hints of a field, or of a script or component itself, as the generator copied them: what an
/// inspector shows beside it.</summary>
/// <param name="doc">The summary of the doc comment: the tooltip.</param>
public sealed class FieldHints(string? doc, params Attribute[] hints)
{
    /// <summary>No doc and no hints.</summary>
    public static readonly FieldHints None = new(null);

    public string? Doc { get; } = doc;

    private readonly Attribute[] _all = hints;
    public IReadOnlyList<Attribute> All => _all;

    /// <summary>The hint of type <typeparamref name="T"/>, or null: <c>field.Hints.Get&lt;RangeAttribute&gt;()</c>. Takes no memory.</summary>
    public T? Get<T>() where T : Attribute
    {
        foreach (var hint in _all)
            if (hint is T found) return found;
        return null;
    }
}
