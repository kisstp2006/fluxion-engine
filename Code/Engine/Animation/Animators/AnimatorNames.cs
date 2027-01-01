// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Immutable;

namespace Fluxion.Animation.Animators;

/// <summary>What an <c>.animator</c> file calls each choice, at the place that the choice has in its enum:
/// <code>AnimatorNames.Conditions[(int)ConditionMode.NotEqual]   // not_equal</code></summary>
public static class AnimatorNames
{
    /// <summary>Of <see cref="AnimatorParameterKind"/>.</summary>
    public static ImmutableArray<string> Parameters { get; } = ["float", "int", "bool", "trigger"];
    /// <summary>Of <see cref="ConditionMode"/>.</summary>
    public static ImmutableArray<string> Conditions { get; } = ["if", "if_not", "greater", "less", "equals", "not_equal"];
    /// <summary>Of <see cref="InterruptionSource"/>.</summary>
    public static ImmutableArray<string> Interruptions { get; } = ["none", "current", "next", "current_then_next", "next_then_current"];
    /// <summary>Of <see cref="TransitionBlend"/>.</summary>
    public static ImmutableArray<string> Blends { get; } = ["crossfade", "inertialize"];
    /// <summary>Of <see cref="MotionKind"/>; a clip and no motion at all have none.</summary>
    public static ImmutableArray<string> Trees { get; } = ["", "", "1d", "simple_directional", "freeform_directional", "freeform_cartesian", "direct"];
    /// <summary>Of <see cref="Evaluation.LayerMode"/>.</summary>
    public static ImmutableArray<string> Layers { get; } = ["override", "additive"];

    /// <summary>The place of a name among those of its kind, or another where it is none of them.</summary>
    public static int Find(ImmutableArray<string> names, string? name, int otherwise) => name is not null && names.IndexOf(name) is >= 0 and var found ? found : otherwise;

    /// <summary>Whether a condition asks of a parameter what one of its kind can be asked: whether it is set, or how it stands to a number.</summary>
    public static bool Fits(ConditionMode mode, AnimatorParameterKind kind) => mode switch
    {
        ConditionMode.If or ConditionMode.IfNot => kind is AnimatorParameterKind.Bool or AnimatorParameterKind.Trigger,
        ConditionMode.Greater or ConditionMode.Less => kind is AnimatorParameterKind.Float or AnimatorParameterKind.Int,
        _ => kind == AnimatorParameterKind.Int,
    };
}
