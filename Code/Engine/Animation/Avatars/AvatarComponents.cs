// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Fluxion.Animation.Humanoid;
using Fluxion.Core.Resources;
using Fluxion.Ecs;

namespace Fluxion.Animation.Avatars;

/// <summary>That the entity it is on is the root of a model's person: which of its bones is which of a person's, how it
/// looks, what it says of itself and what swings on it, in the <see cref="HumanoidRig"/> it holds.</summary>
[Component(Name = "Avatar3D", SnakeCaseFields = true)]
public struct Avatar3D
{
    public Handle<HumanoidRig> Rig;

    public static Avatar3D Of(Handle<HumanoidRig> rig) => new() { Rig = rig };
}

/// <summary>What an avatar looks at.</summary>
public enum LookMode : byte
{
    /// <summary>Nothing: its eyes go back to rest once, then are left as an animation or a script turns them.</summary>
    None,
    /// <summary>The way <see cref="LookAt3D.Yaw"/> and <see cref="LookAt3D.Pitch"/> say, which an animation keys.</summary>
    Angles,
    /// <summary>The entity <see cref="LookAt3D.Target"/> names.</summary>
    Entity,
    /// <summary>A point the game gives each frame, <see cref="LookAt3D.Point"/>: the camera's, say.</summary>
    Point,
}

/// <summary>Where the avatar whose root it is on looks: its eyes follow, from a little above its head bone, against the
/// way it faces with its head turned as it is, as far as its VRM's maps say, by its eye bones or its look
/// expressions.</summary>
[Component(Name = "LookAt3D", SnakeCaseFields = true)]
public struct LookAt3D
{
    public LookMode Mode;
    /// <summary>What it looks at in <see cref="LookMode.Entity"/>.</summary>
    public EntityId Target;
    /// <summary>What it looks at in <see cref="LookMode.Point"/>, in the world.</summary>
    public Vector3 Point;
    /// <summary>How far to its left it looks, in degrees: to its right below nought.</summary>
    public float Yaw;
    /// <summary>How far up it looks, in degrees: down below nought.</summary>
    public float Pitch;
    /// <summary>How far its eyes follow, in degrees, one to one, in place of its VRM's maps; nought for the maps.</summary>
    public float EyeRange;
    /// <summary>Whether its look turned its eyes, to be put back once it looks at nothing: the engine's.</summary>
    [Browsable(false)] public bool Turned;

    /// <summary>The maps its eyes follow by: the rig's, or its eye range's.</summary>
    public readonly LookAtMaps MapsOf(HumanoidRig rig)
    {
        if (!(EyeRange > 0)) return rig.LookAt;
        var range = new RangeMap(EyeRange, rig.LookAt.Kind == LookAtKind.Bone ? EyeRange : 1);
        return rig.LookAt with { HorizontalInner = range, HorizontalOuter = range, VerticalDown = range, VerticalUp = range };
    }
}

/// <summary>The faces VRM names, in its order: each a field of <see cref="Expressions3D"/>.</summary>
public enum ExpressionPreset : byte
{
    Happy, Angry, Sad, Relaxed, Surprised, Aa, Ih, Ou, Ee, Oh, Blink, BlinkLeft, BlinkRight, LookUp, LookDown, LookLeft, LookRight, Neutral,
}

/// <summary>How an expression takes down the blinks, the looks or the mouth while it is made: not, all the way while
/// it is made at all, or by its weight.</summary>
public enum ExpressionOverride : byte { None, Block, Blend }

/// <summary>A morph an expression moves: morph <see cref="Index"/> of the mesh of the entity at <see cref="Path"/> from
/// the avatar's root, as far as <see cref="Weight"/> when it is made all the way.</summary>
public readonly record struct MorphBind(string Path, int Index, float Weight);

/// <summary>One of a model's expressions.</summary>
public sealed record Expression(string Name)
{
    public ExpressionPreset? Preset { get; init; }
    public bool Binary { get; init; }
    public ExpressionOverride OverrideBlink { get; init; }
    public ExpressionOverride OverrideLookAt { get; init; }
    public ExpressionOverride OverrideMouth { get; init; }
    public MorphBind[] Morphs { get; init; } = [];
}

/// <summary>A model's expressions: its presets first in <see cref="ExpressionPreset"/>'s order, then its own, no more
/// than <see cref="Expressions3D.MaxCustom"/>.</summary>
public sealed class ExpressionSet
{
    /// <summary>How many presets VRM names.</summary>
    public const int PresetCount = (int)ExpressionPreset.Neutral + 1;

    private static readonly string[] PresetNames =
        ["happy", "angry", "sad", "relaxed", "surprised", "aa", "ih", "ou", "ee", "oh", "blink", "blinkLeft", "blinkRight", "lookUp", "lookDown", "lookLeft", "lookRight", "neutral"];
    private static readonly string[] FieldNames =
        ["happy", "angry", "sad", "relaxed", "surprised", "aa", "ih", "ou", "ee", "oh", "blink", "blink_left", "blink_right", "look_up", "look_down", "look_left", "look_right", "neutral"];

    /// <summary>The set of <paramref name="expressions"/>, which put their presets first.</summary>
    public ExpressionSet(IReadOnlyList<Expression> expressions)
    {
        Expressions = [.. expressions];
        while (Presets < Expressions.Length && Expressions[Presets].Preset != null) Presets++;
    }

    public Expression[] Expressions { get; }
    /// <summary>How many of the first are presets.</summary>
    public int Presets { get; }
    public int Count => Expressions.Length;

    /// <summary>A preset's name as VRM 1.0 spells it: <c>blinkLeft</c>.</summary>
    public static string NameOf(ExpressionPreset preset) => PresetNames[(int)preset];

    /// <summary>The preset a name means, VRM's spelling or the field's; false for none.</summary>
    public static bool TryPreset(string name, out ExpressionPreset preset)
    {
        var at = Array.IndexOf(PresetNames, name);
        if (at < 0) at = Array.IndexOf(FieldNames, name);
        preset = (ExpressionPreset)Math.Max(at, 0);
        return at >= 0;
    }

    /// <summary>The place of the expression called <paramref name="name"/>: its own name, or a preset by VRM 1.0's
    /// spelling or its field's; -1 for none.</summary>
    public int Find(string name)
    {
        for (var at = 0; at < Expressions.Length; at++)
        {
            var held = Expressions[at];
            if (held.Name == name) return at;
            if (held.Preset is { } preset && FieldNames[(int)preset] == name) return at;
        }
        return -1;
    }

    /// <summary>The field of an <see cref="Expressions3D"/> expression <paramref name="at"/> is kept in, as a track
    /// names it: <c>happy</c>, <c>custom[2]</c>; null for one past them.</summary>
    public string? FieldPath(int at)
    {
        if (Expressions[at].Preset is { } preset) return FieldNames[(int)preset];
        var own = at - Presets;
        return own < Expressions3D.MaxCustom ? $"custom[{own}]" : null;
    }

    /// <summary>How far each of the first <paramref name="made"/>'s length of expressions is made, VRM's way: a binary
    /// one all the way past a half; one that overrides takes down the blinks, the looks or the mouth, all the way for
    /// a block and by its weight for a blend; a binary one taken down at all is not made.</summary>
    public void MadeOf(in Expressions3D weights, Span<float> made)
    {
        float blink = 1, look = 1, mouth = 1;
        for (var at = 0; at < made.Length; at++)
        {
            var expression = Expressions[at];
            var given = Math.Clamp(weights.WeightAt(this, at), 0, 1);
            made[at] = !expression.Binary ? given : given > 0.5f ? 1 : 0;
            blink -= Overridden(expression.OverrideBlink, made[at]);
            look -= Overridden(expression.OverrideLookAt, made[at]);
            mouth -= Overridden(expression.OverrideMouth, made[at]);
        }
        blink = MathF.Max(blink, 0);
        look = MathF.Max(look, 0);
        mouth = MathF.Max(mouth, 0);
        for (var at = 0; at < made.Length; at++)
        {
            var expression = Expressions[at];
            if (expression.Preset is not { } preset) continue;
            if (preset is ExpressionPreset.Blink or ExpressionPreset.BlinkLeft or ExpressionPreset.BlinkRight) made[at] *= blink;
            if (preset is ExpressionPreset.LookUp or ExpressionPreset.LookDown or ExpressionPreset.LookLeft or ExpressionPreset.LookRight) made[at] *= look;
            if (preset is ExpressionPreset.Aa or ExpressionPreset.Ih or ExpressionPreset.Ou or ExpressionPreset.Ee or ExpressionPreset.Oh) made[at] *= mouth;
            if (expression.Binary && made[at] < 1) made[at] = 0;
        }
    }

    private static float Overridden(ExpressionOverride how, float made) => how switch
    {
        ExpressionOverride.Block => made > 0 ? 1 : 0,
        ExpressionOverride.Blend => made,
        _ => 0,
    };
}

/// <summary>How far an avatar makes each of its expressions, from nought to one: each preset a field of its own that a
/// track keys as any number, <c>Expressions3D.happy</c>, and the avatar's own in <see cref="Custom"/>. Each frame they
/// are drawn into the morphs they move, which are theirs then.</summary>
[Component(Name = "Expressions3D", SnakeCaseFields = true)]
public struct Expressions3D
{
    /// <summary>How many of its own expressions an avatar has room for.</summary>
    public const int MaxCustom = 64;

    public Handle<ExpressionSet> Set;
    public float Happy, Angry, Sad, Relaxed, Surprised, Aa, Ih, Ou, Ee, Oh, Blink, BlinkLeft, BlinkRight, LookUp, LookDown, LookLeft, LookRight, Neutral;
    /// <summary>The avatar's own expressions' weights, in its order.</summary>
    public CustomExpressionWeights Custom;

    public static Expressions3D Of(Handle<ExpressionSet> set) => new() { Set = set };

    /// <summary>The weight of a preset, in place.</summary>
    [UnscopedRef]
    public ref float PresetWeight(ExpressionPreset preset) => ref Unsafe.Add(ref Happy, (int)preset);

    /// <summary>Where the weight of <paramref name="set"/>'s expression <paramref name="at"/> is kept: its preset's
    /// field, or its place among <see cref="Custom"/>; a null reference for one past them.</summary>
    [UnscopedRef]
    public ref float WeightOf(ExpressionSet set, int at)
    {
        if (set.Expressions[at].Preset is { } preset) return ref PresetWeight(preset);
        var own = at - set.Presets;
        return ref own < MaxCustom ? ref Custom[own] : ref Unsafe.NullRef<float>();
    }

    /// <summary>The weight of <paramref name="set"/>'s expression <paramref name="at"/>: nought for one past them.</summary>
    public readonly float WeightAt(ExpressionSet set, int at)
    {
        if (set.Expressions[at].Preset is { } preset) return Unsafe.Add(ref Unsafe.AsRef(in Happy), (int)preset);
        var own = at - set.Presets;
        return own < MaxCustom ? Custom[own] : 0;
    }
}

/// <summary>An avatar's own expressions' weights.</summary>
[InlineArray(Expressions3D.MaxCustom)]
public struct CustomExpressionWeights
{
    private float _first;
}

/// <summary>A joint a spring turns: where it is, where its tail is in its own space at rest, how it is turned from its
/// parent at rest (an entity's; a bone's is its skeleton's), and how it swings.</summary>
public sealed record SpringJoint(BonePlace Place, Vector3 Tail)
{
    public Quaternion Rest { get; init; } = Quaternion.Identity;
    /// <summary>How big its tail is, against the colliders.</summary>
    public float HitRadius { get; init; }
    /// <summary>How hard its tail is pulled back to where it hangs at rest.</summary>
    public float Stiffness { get; init; } = 1;
    public float GravityPower { get; init; }
    public Vector3 GravityDirection { get; init; } = -Vector3.UnitY;
    /// <summary>How much of what its tail carried on with is lost each step: none to all of it.</summary>
    public float Drag { get; init; } = 0.5f;
}

/// <summary>What keeps a spring's tails out: a ball, or a capsule from <see cref="Offset"/> to <see cref="Tail"/>, in
/// its place's space.</summary>
public sealed record SpringCollider(BonePlace Place, float Radius)
{
    public Vector3 Offset { get; init; }
    public Vector3? Tail { get; init; }
}

/// <summary>A chain of joints that swings as one: each joint before those it carries, the rig's colliders that keep
/// its tails out by their places, and what its tails move with (none for the world).</summary>
public sealed record Spring(string Name, SpringJoint[] Joints)
{
    public int[] Colliders { get; init; } = [];
    public BonePlace? Center { get; init; }
}

/// <summary>That the avatar whose root it is on swings its spring bones, in <see cref="AvatarWorld.SpringStepsPerSecond"/> steps.</summary>
[Component(Name = "SpringBones3D", SnakeCaseFields = true)]
public struct SpringBones3D
{
    /// <summary>How fast they swing against the game's time: nought holds them where they are.</summary>
    public float TimeScale = 1;
    /// <summary>A push on every tail in the world, the way gravity pulls: its length how hard.</summary>
    public Vector3 Wind;
    /// <summary>How far its root may move in one frame before they are put back at rest; nought for never.</summary>
    public float ResetDistance = 1;

    public SpringBones3D() { }
}

/// <summary>How a node constraint turns its node from its source.</summary>
public enum ConstraintKind : byte
{
    /// <summary>Turned about one of its axes as far as its source turns about it.</summary>
    Roll,
    /// <summary>Turned so one of its axes points at its source.</summary>
    Aim,
    /// <summary>Turned as far as its source turns from rest.</summary>
    Rotation,
}

/// <summary>One of a node's axes, as VRM's constraints name them.</summary>
public enum ConstraintAxis : byte { PositiveX, NegativeX, PositiveY, NegativeY, PositiveZ, NegativeZ }

/// <summary>A node VRM turns by another, each frame after the expressions and before the springs: VRMC_node_constraint.
/// <see cref="Axis"/> is the roll's or the aim's.</summary>
public sealed record NodeConstraint(ConstraintKind Kind, BonePlace Destination, BonePlace Source)
{
    public ConstraintAxis Axis { get; init; }
    public float Weight { get; init; } = 1;
    /// <summary>How the source and the destination are turned from their parents at rest: an entity's; a bone's is its
    /// skeleton's.</summary>
    public Quaternion SourceRest { get; init; } = Quaternion.Identity;
    public Quaternion DestinationRest { get; init; } = Quaternion.Identity;
}

/// <summary>Who sees a mesh of an avatar: both, all but its own eyes for what hangs from the head (<c>auto</c>), or
/// only from elsewhere, or only from its own eyes.</summary>
public enum FirstPersonKind : byte { Auto, Both, ThirdPersonOnly, FirstPersonOnly }

/// <summary>What a VRM says of who sees the mesh of the entity at <see cref="Path"/>.</summary>
public readonly record struct FirstPersonMesh(string Path, FirstPersonKind Kind);
