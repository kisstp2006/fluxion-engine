// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Animators;
using Fluxion.Animation.Avatars;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;

namespace Fluxion.Animation;

/// <summary>What every world's animation starts with; a world changes its own on <see cref="AnimatorWorld"/> and
/// <see cref="AvatarWorld"/>.</summary>
[ProjectSettings("animation", Label = "Animation")]
public sealed class AnimationSettings
{
    /// <summary>How far from the camera an animator that may be culled is posed every frame, and how far every second one: beyond that
    /// it is every fourth. One that is always animated is posed every frame wherever it is.</summary>
    [Usual(0, 500), Unit("m")] public float FullRateDistance = AnimatorWorld.UsualFullRateDistance, HalfRateDistance = AnimatorWorld.UsualHalfRateDistance;

    /// <summary>In how many steps a second the spring bones of avatars swing: more keeps short, stiff ones and thin colliders truer on a
    /// fast screen, and costs as much more. They swing as fast and as far with any.</summary>
    [Usual(30, 240), Unit("Hz")] public float SpringStepsPerSecond = AvatarWorld.UsualSpringSteps;
}
