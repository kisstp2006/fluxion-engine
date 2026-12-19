// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>What the headset saw this frame, in the play space, for <see cref="FollowXrRig3D"/> to place the rig by, and
/// what the rig's origin asks of the headset. <see cref="XrService"/> fills it as each frame starts, placing the play space
/// as asked before the frame locates anything in it.</summary>
public sealed class XrTracking3D : WorldModule
{
    private readonly Posef[] _hands = new Posef[XrHeadset.HandSlots];
    private readonly bool[] _handsTracked = new bool[XrHeadset.HandSlots];

    /// <summary>The head in the play space, as last tracked.</summary>
    public Posef Head { get; internal set; } = Posef.Identity;

    /// <summary>Whether a headset's session runs, so that <see cref="Head"/> follows the head.</summary>
    public bool Running { get; internal set; }

    /// <summary>Whether a headset is open: only then is a game without a rig given one.</summary>
    public bool HeadsetOpen { get; internal set; }

    /// <summary>The floor the origin asks for, taken as the next frame starts, and whether it asks to be recentred, kept
    /// until the headset has.</summary>
    internal XrFloor FloorWanted;
    internal bool RecenterWanted;

    protected override void Initialize() { }

    /// <summary>Where a hand aims or is held in the play space this frame; false unless the game has the focus and the
    /// runtime tracks the hand.</summary>
    public bool TryHand(XrHand hand, XrHandPose pose, out Posef placed)
    {
        var slot = XrHeadset.SlotOf(hand, pose);
        placed = _hands[slot];
        return _handsTracked[slot];
    }

    /// <summary>What <paramref name="headset"/> saw this frame; with none, nothing is tracked.</summary>
    internal void Fill(XrHeadset? headset)
    {
        HeadsetOpen = headset is not null;
        Running = headset is { IsRunning: true };
        if (headset is not null) Head = headset.Head;
        for (var hand = XrHand.Left; hand <= XrHand.Right; hand++)
            for (var pose = XrHandPose.Aim; pose <= XrHandPose.Grip; pose++)
            {
                var slot = XrHeadset.SlotOf(hand, pose);
                _handsTracked[slot] = headset is not null && headset.Hand(hand, pose, out _hands[slot]);
            }
    }
}
