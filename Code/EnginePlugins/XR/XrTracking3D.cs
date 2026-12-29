// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>What the headset saw this frame, in the play space, for <see cref="FollowXrRig3D"/> to place the rig by, and
/// what the rig's origin asks of the headset. <see cref="XrService"/> fills it as each frame starts, placing the play space
/// as asked before the frame locates anything in it. Scripts ask it what the hands do, and buzz them.</summary>
public sealed class XrTracking3D : WorldModule, IScriptCurrent<XrTracking3D>
{
    private readonly XrHandInput[] _hands = new XrHandInput[XrControllers.HandCount];
    private XrHeadset? _headset;

    static XrTracking3D IScriptCurrent<XrTracking3D>.Current => ApiCall.Current<GameWorld>().ModuleOrAdd<XrTracking3D>();

    /// <summary>The head in the play space, as last tracked.</summary>
    public Posef Head { get; internal set; } = Posef.Identity;

    /// <summary>Whether a headset's session runs, so that <see cref="Head"/> follows the head.</summary>
    public bool Running { get; internal set; }

    /// <summary>Whether a headset is open: only then is a game without a rig given one.</summary>
    [ScriptApi, GraphNode("Is a headset worn", "Headset", Icon = "eye", Words = "vr xr open")]
    public bool HeadsetOpen { get; internal set; }

    /// <summary>How much of the view's edges is darkened, from 0 for none to 1 for a narrow tunnel: what makes moving and
    /// turning without the body easier on the stomach.</summary>
    [ScriptApi, GraphNode("How dark the edge of the view is", "Headset", Icon = "eye", Words = "vr vignette comfort")]
    public float Vignette { get; set; }

    /// <summary>Where the dark is full at a <see cref="Vignette"/> of 1, in degrees from straight ahead, from 12 to 60; and its colour.</summary>
    [ScriptApi, GraphNode("How wide the clear view is", "Headset", Icon = "eye", Words = "vr vignette comfort")]
    public float VignetteOpening { get; set; } = UsualVignetteOpening;
    [ScriptApi, GraphNode("Colour of the view's edge", "Headset", Icon = "eye", Words = "vr vignette comfort")]
    public Color VignetteColor { get; set; } = Color.Black;
    public const float UsualVignetteOpening = 25;

    /// <summary>The project's, for how far what is squeezed counts as pressed.</summary>
    internal XrSettings Settings = new();

    /// <summary>How black the whole view is, from 0 for none to 1 for nothing seen: for a head in a wall, or a cut from one
    /// place to another. An <c>XrLocomotion3D</c> with a body sets it.</summary>
    [ScriptApi, GraphNode("How far the view is faded out", "Headset", Icon = "eye", Words = "vr black screen")]
    public float Fade { get; set; }

    /// <summary>Whether something else draws the player's hands, an avatar say, so that the bare ones are not.</summary>
    public bool HandsDrawn { get; set; }

    /// <summary>The hand whose ray the game takes for its pointer: the one that pulled its trigger last.</summary>
    public XrHand PointingHand { get; internal set; } = XrHand.Right;

    /// <summary>The floor the origin asks for, taken as the next frame starts, and whether it asks to be recentred, kept
    /// until the headset has.</summary>
    internal XrFloor FloorWanted;

    /// <summary>How high the player's own floor is in the world with the play space at <paramref name="origin"/>.</summary>
    internal float FloorIn(in Transform3D origin) => origin.Position.Y - FloorBelow * origin.Scale.Y;

    /// <summary>How far below the play space's origin the player's own floor is, in the play space.</summary>
    internal float FloorBelow => FloorWanted == XrFloor.Seated ? XrHeadset.GuessedEyeHeight : 0;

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

    /// <summary>A hand's joints in the play space, by <see cref="HandJoint"/>; empty while the headset does not see them.</summary>
    public ReadOnlySpan<HandJointPlace> Joints(XrHand hand) => _headset is null ? default : _headset.Joints(hand);

    /// <summary>How far a hand's trigger is pulled, from 0 to 1.</summary>
    [ScriptApi, GraphNode("How far a hand's trigger is pulled", "Headset", Icon = "hand", Words = "vr controller")]
    public float Trigger(XrHand hand) => _hands[(int)hand].Trigger;

    /// <summary>How far a hand's grip is squeezed, from 0 to 1.</summary>
    [ScriptApi, GraphNode("How hard a hand squeezes", "Headset", Icon = "hand", Words = "vr controller grip")]
    public float Squeeze(XrHand hand) => _hands[(int)hand].Squeeze;

    /// <summary>A hand's thumbstick, right and up positive.</summary>
    [ScriptApi, GraphNode("Way of a hand's stick", "Headset", Icon = "directions", Words = "vr controller thumbstick")]
    public Vector2 Stick(XrHand hand) => _hands[(int)hand].Stick;

    /// <summary>How fast a hand moves in the play space, in metres a second.</summary>
    [ScriptApi, GraphNode("How fast a hand moves", "Headset", Icon = "hand", Words = "vr controller velocity throw")]
    public Vector3 HandVelocity(XrHand hand) => _hands[(int)hand].Velocity;

    /// <summary>Buzzes a hand's controller for <paramref name="seconds"/> as hard as <paramref name="strength"/> says, from
    /// 0 to 1; nothing without a headset.</summary>
    [ScriptApi, GraphNode("Buzz a hand", "Headset", Icon = "hand", Words = "vr controller haptic vibrate")]
    public void Buzz(XrHand hand, float strength, float seconds) => _headset?.Buzz(hand, strength, seconds);

    /// <summary>Centres the play space on the player, once the headset can find the head.</summary>
    [ScriptApi, GraphNode("Put the player in the middle", "Headset", Icon = "home", Words = "vr recenter")]
    public void Recenter() => RecenterWanted = true;

    /// <summary>What <paramref name="headset"/> saw this frame; with none, nothing is tracked.</summary>
    internal void Fill(XrHeadset? headset)
    {
        _headset = headset;
        HeadsetOpen = headset is not null;
        Running = headset is { IsRunning: true };
        if (headset is not null) Head = headset.Head;
        for (var hand = XrHand.Left; hand <= XrHand.Right; hand++) _hands[(int)hand] = headset?.Hand(hand) ?? default;
    }
}
