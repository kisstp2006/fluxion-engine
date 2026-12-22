// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Input;
using Fluxion.Platform;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>What one hand's controller holds this frame.</summary>
public struct XrHandInput
{
    /// <summary>Where it points and where it is held, in the play space; read them only while <see cref="AimTracked"/> and
    /// <see cref="GripTracked"/>.</summary>
    public Posef Aim, Grip;
    public bool AimTracked, GripTracked;
    /// <summary>Whether this is a bare hand the headset sees, standing in for a controller.</summary>
    public bool Bare;
    /// <summary>How fast the held controller moves, in metres a second, and turns, in radians a second about each axis of
    /// the play space; nought where the runtime does not say.</summary>
    public Vector3 Velocity, Spin;
    /// <summary>How far the trigger and the grip are squeezed, from 0 to 1.</summary>
    public float Trigger, Squeeze;
    /// <summary>The thumbstick, right and up positive.</summary>
    public Vector2 Stick;
    /// <summary>A or X, B or Y, the stick pressed in, and the menu button, which only the left hand has.</summary>
    public bool Primary, Secondary, StickPressed, Menu;
}

/// <summary>The two hand controllers of an open headset: their poses, buttons, sticks and triggers, read once a frame
/// while the game has the focus, and their buzz. They are bound for the Touch controllers of a Quest 2 and, where the
/// runtime knows them, the Touch Plus of a Quest 3.</summary>
internal sealed class XrControllers : IDisposable
{
    public const int HandCount = 2;
    private const int PosesPerHand = 2;
    /// <summary>How far a squeezed grip is a pressed shoulder button, and how far it must open again to let go.</summary>
    private const float SqueezePressed = 0.6f, SqueezeReleased = 0.4f;
    private const double NanosecondsPerSecond = 1e9;

    private const SpaceLocationFlags Placed = SpaceLocationFlags.OrientationValid | SpaceLocationFlags.PositionValid;

    private readonly XrSession _session;
    private readonly XrActionSet[] _sets;
    private readonly ulong[] _hands;
    private readonly XrSpace[] _spaces = new XrSpace[HandCount * PosesPerHand];
    private readonly XrAction _trigger, _squeeze, _stick, _stickPress, _primary, _secondary, _menu, _buzz;
    private readonly XrHandInput[] _held = new XrHandInput[HandCount];
    private readonly bool[] _squeezed = new bool[HandCount];
    /// <summary>The player's hands without controllers, where the headset follows them.</summary>
    private readonly XrBareHands? _bare;

    public XrControllers(XrInstance instance, XrSession session, bool followHands)
    {
        _session = session;
        var set = instance.CreateActionSet("fluxion-rig", "Fluxion rig");
        _sets = [set];
        _hands = [instance.StringToPath(XrPaths.LeftHand), instance.StringToPath(XrPaths.RightHand)];
        var bindings = new List<ActionBinding>();

        // An action of both hands, bound to each hand's input of the same name, or to its own.
        XrAction Bound(string name, string shown, ActionType type, string left, string right)
        {
            var action = set.CreateAction(name, shown, type, _hands);
            if (left != "") bindings.Add(new(action, XrPaths.LeftHand + left));
            if (right != "") bindings.Add(new(action, XrPaths.RightHand + right));
            return action;
        }

        XrAction BothHands(string name, string shown, ActionType type, string input) => Bound(name, shown, type, input, input);

        var aim = BothHands("aim", "Aim", ActionType.PoseInput, "/input/aim/pose");
        var grip = BothHands("grip", "Grip", ActionType.PoseInput, "/input/grip/pose");
        _trigger = BothHands("trigger", "Trigger", ActionType.FloatInput, "/input/trigger/value");
        _squeeze = BothHands("squeeze", "Squeeze", ActionType.FloatInput, "/input/squeeze/value");
        _stick = BothHands("stick", "Thumbstick", ActionType.Vector2fInput, "/input/thumbstick");
        _stickPress = BothHands("stick-press", "Thumbstick pressed", ActionType.BooleanInput, "/input/thumbstick/click");
        _primary = Bound("primary", "A or X", ActionType.BooleanInput, "/input/x/click", "/input/a/click");
        _secondary = Bound("secondary", "B or Y", ActionType.BooleanInput, "/input/y/click", "/input/b/click");
        _menu = Bound("menu", "Menu", ActionType.BooleanInput, "/input/menu/click", "");
        _buzz = BothHands("buzz", "Buzz", ActionType.VibrationOutput, "/output/haptic");

        var suggested = bindings.ToArray();
        instance.SuggestBindings(XrPaths.OculusTouch, suggested);
        if (instance.Has(XrExtensions.TouchPlus)) instance.SuggestBindings(XrPaths.MetaTouchPlus, suggested);
        session.AttachActionSets(_sets);
        if (followHands && instance.Has(XrExtensions.HandTracking)) _bare = XrBareHands.TryMake(session);
        for (var hand = 0; hand < HandCount; hand++)
        {
            _spaces[hand * PosesPerHand] = session.CreateActionSpace(aim, _hands[hand], Posef.Identity);
            _spaces[hand * PosesPerHand + 1] = session.CreateActionSpace(grip, _hands[hand], Posef.Identity);
        }
    }

    public ref readonly XrHandInput this[XrHand hand] => ref _held[(int)hand];

    /// <summary>A hand's joints in the play space, by <see cref="HandJoint"/>; empty while the headset does not see them.</summary>
    public ReadOnlySpan<HandJointPlace> Joints(XrHand hand) => _bare is null ? default : _bare.Joints(hand);

    /// <summary>Reads both hands, placed in <paramref name="play"/> at <paramref name="time"/>, the head last seen at
    /// <paramref name="head"/>.</summary>
    public void Read(XrSpace play, long time, in Posef head)
    {
        if (_session.SyncActions(_sets) < 0)
        {
            LetGo();
            return;
        }
        for (var hand = 0; hand < HandCount; hand++)
        {
            ref var held = ref _held[hand];
            held.AimTracked = Locate(_spaces[hand * PosesPerHand], play, time, ref held.Aim);
            held.GripTracked = Locate(_spaces[hand * PosesPerHand + 1], play, time, ref held.Grip, ref held.Velocity, ref held.Spin);
            (held.Trigger, held.Squeeze) = (Pull(_trigger, hand), Pull(_squeeze, hand));
            held.Stick = _stick.GetState(_session, _hands[hand], out Vector2State stick) >= 0 && stick.IsActive ? stick.Current : default;
            (held.Primary, held.Secondary) = (Pressed(_primary, hand), Pressed(_secondary, hand));
            (held.StickPressed, held.Menu) = (Pressed(_stickPress, hand), Pressed(_menu, hand));
            held.Bare = false;
        }
        _bare?.Read(play, time, head, _held);
    }

    /// <summary>Nothing is held and no hand is found: what a game out of the focus sees.</summary>
    public void LetGo()
    {
        Array.Clear(_held);
        _bare?.LetGo();
    }

    /// <summary>Buzzes a hand for <paramref name="seconds"/> as hard as <paramref name="strength"/> says, from 0 to 1.</summary>
    public void Buzz(XrHand hand, float strength, float seconds) =>
        _buzz.ApplyHaptic(_session, _hands[(int)hand], (long)(Math.Max(seconds, 0) * NanosecondsPerSecond), XrAction.UnspecifiedFrequency, Math.Clamp(strength, 0, 1));

    /// <summary>Both hands as one controller: the left hand's stick, trigger, X and Y are its left side and the right
    /// hand's its right, a squeezed grip is a shoulder button, and the menu button is Start.</summary>
    public PadReading AsPad(bool connected)
    {
        var pad = new PadReading { Connected = connected };
        if (!connected) return pad;
        ref readonly var left = ref _held[(int)XrHand.Left];
        ref readonly var right = ref _held[(int)XrHand.Right];
        pad.Hold(GamepadButton.A, right.Primary);
        pad.Hold(GamepadButton.B, right.Secondary);
        pad.Hold(GamepadButton.X, left.Primary);
        pad.Hold(GamepadButton.Y, left.Secondary);
        pad.Hold(GamepadButton.Start, left.Menu);
        pad.Hold(GamepadButton.LeftThumb, left.StickPressed);
        pad.Hold(GamepadButton.RightThumb, right.StickPressed);
        pad.Hold(GamepadButton.LeftBumper, Squeezed(XrHand.Left));
        pad.Hold(GamepadButton.RightBumper, Squeezed(XrHand.Right));
        // A controller's stick is negative upward.
        pad.Push(GamepadAxis.LeftX, left.Stick.X);
        pad.Push(GamepadAxis.LeftY, -left.Stick.Y);
        pad.Push(GamepadAxis.RightX, right.Stick.X);
        pad.Push(GamepadAxis.RightY, -right.Stick.Y);
        pad.Push(GamepadAxis.LeftTrigger, left.Trigger);
        pad.Push(GamepadAxis.RightTrigger, right.Trigger);
        return pad;
    }

    /// <summary>Whether a squeezed control counts as pressed, given whether it did before: it lets go later than it takes
    /// hold, so that a hand resting on the edge does not flicker.</summary>
    internal static bool IsPressed(float squeezed, bool before) => squeezed >= (before ? SqueezeReleased : SqueezePressed);

    private bool Squeezed(XrHand hand) => _squeezed[(int)hand] = IsPressed(_held[(int)hand].Squeeze, _squeezed[(int)hand]);

    private static bool Locate(XrSpace space, XrSpace play, long time, ref Posef pose)
    {
        if (space.Locate(play, time, out var found) < 0 || (found.Flags & Placed) != Placed) return false;
        pose = found.Pose;
        return true;
    }

    private static bool Locate(XrSpace space, XrSpace play, long time, ref Posef pose, ref Vector3 velocity, ref Vector3 spin)
    {
        if (space.Locate(play, time, out var found, out var moving) < 0 || (found.Flags & Placed) != Placed) return false;
        pose = found.Pose;
        velocity = (moving.Flags & SpaceVelocityFlags.LinearValid) != 0 ? moving.Linear : Vector3.Zero;
        spin = (moving.Flags & SpaceVelocityFlags.AngularValid) != 0 ? moving.Angular : Vector3.Zero;
        return true;
    }

    private float Pull(XrAction action, int hand) => action.GetState(_session, _hands[hand], out FloatState pull) >= 0 && pull.IsActive ? pull.Current : 0;

    private bool Pressed(XrAction action, int hand) =>
        action.GetState(_session, _hands[hand], out BooleanState button) >= 0 && button.IsActive && button.Current;

    /// <summary>Lets go of the hands' spaces; the actions go once the session has, with <see cref="DisposeActions"/>.</summary>
    public void Dispose()
    {
        _bare?.Dispose();
        foreach (var space in _spaces) space?.Dispose();
    }

    public void DisposeActions() => _sets[0].Dispose();
}
