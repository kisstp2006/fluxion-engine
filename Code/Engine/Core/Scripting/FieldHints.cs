// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Scripting;

/// <summary>
/// What an inspector is told of a field beside its type and value. Put on a script's or a component's field (or
/// auto-property), each is copied by the generator into the field's <see cref="FieldHints"/>, made there as written,
/// with no reflection. Every hint of the engine derives from this; .NET's own designer attributes of
/// <c>System.ComponentModel</c> (<c>[Category]</c>, <c>[Description]</c>, <c>[DisplayName]</c>, <c>[ReadOnly]</c>...) are
/// copied too.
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

/// <summary>Text written over several lines.</summary>
public sealed class MultilineAttribute : FieldHintAttribute;

/// <summary>The files an <see cref="Assets.AssetId"/> may be, by their endings: <c>[AssetFilter("png", "jpg")]</c>. A
/// <c>Handle&lt;T&gt;</c> is filtered by its type already.</summary>
public sealed class AssetFilterAttribute(params string[] endings) : FieldHintAttribute
{
    public IReadOnlyList<string> Endings { get; } = endings;
}

/// <summary>What a number is measured in, shown beside it: <c>[Unit("m")]</c>. An angle is held in radians, and one in
/// <c>"°"</c> is shown in degrees; a <see cref="RangeAttribute"/> is always in what the field holds.</summary>
public sealed class UnitAttribute(string unit) : FieldHintAttribute
{
    public string Unit { get; } = unit;
}

/// <summary>
/// The names a script, a component, a field of theirs or an enum's member had before it was renamed, so that scenes
/// saved with one still open. A former name is read and never written.
/// <code>
/// [FormerName("Game.OldDoor")]
/// public sealed class Door : Script { [FormerName("Speed")] public float OpeningSpeed = 1; }
/// </code>
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property)]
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

    public IReadOnlyList<Attribute> All { get; } = hints;

    /// <summary>The hint of type <typeparamref name="T"/>, or null: <c>field.Hints.Get&lt;RangeAttribute&gt;()</c>.</summary>
    public T? Get<T>() where T : Attribute
    {
        foreach (var hint in All)
            if (hint is T found) return found;
        return null;
    }
}
