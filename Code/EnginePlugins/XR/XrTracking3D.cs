// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>What the headset saw this frame, in the play space, for <see cref="FollowXrRig3D"/> to place the rig by, and
/// what the rig's origin asks of the headset. <see cref="XrService"/> fills it as each frame starts, placing the play space
/// as asked before the frame locates anything in it.</summary>
public sealed class XrTracking3D : WorldModule
{
    private readonly XrHandInput[] _hands = new XrHandInput[XrControllers.HandCount];

    /// <summary>The head in the play space, as last tracked.</summary>
    public Posef Head { get; internal set; } = Posef.Identity;

    /// <summary>Whether a headset's session runs, so that <see cref="Head"/> follows the head.</summary>
    public bool Running { get; internal set; }

    /// <summary>Whether a headset is open: only then is a game without a rig given one.</summary>
    public bool HeadsetOpen { get; internal set; }

    /// <summary>The hand whose ray the game takes for its pointer: the one that pulled its trigger last.</summary>
    public XrHand PointingHand { get; internal set; } = XrHand.Right;

    /// <summary>The floor the origin asks for, taken as the next frame starts, and whether it asks to be recentred, kept
    /// until the headset has.</summary>
    internal XrFloor FloorWanted;
    internal bool RecenterWanted;

    protected override void Initialize() { }

    /// <summary>What a hand's controller holds and where it is; nothing unless the game has the focus.</summary>
    public ref readonly XrHandInput Hand(XrHand hand) => ref _hands[(int)hand];

    /// <summary>Where a hand aims or is held in the play space this frame; false unless the game has the focus and the
    /// runtime tracks the hand.</summary>
    public bool TryHand(XrHand hand, XrHandPose pose, out Posef placed)
    {
        ref readonly var held = ref _hands[(int)hand];
        placed = pose == XrHandPose.Aim ? held.Aim : held.Grip;
        return pose == XrHandPose.Aim ? held.AimTracked : held.GripTracked;
    }

    /// <summary>What <paramref name="headset"/> saw this frame; with none, nothing is tracked.</summary>
    internal void Fill(XrHeadset? headset)
    {
        HeadsetOpen = headset is not null;
        Running = headset is { IsRunning: true };
        if (headset is not null) Head = headset.Head;
        for (var hand = XrHand.Left; hand <= XrHand.Right; hand++) _hands[(int)hand] = headset?.Hand(hand) ?? default;
    }
}
