// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Configuration;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>
/// Where the game's flat layers are shown in the play space. A 2D game's are a big screen that stays where the player put
/// it, moved and sized by the handle under it; a 3D game's are a panel that waits in place until the head turns or moves
/// away from it, then glides back in front.
/// </summary>
internal sealed class XrScreen(XrSettings settings)
{
    /// <summary>How small, large, near and far the player may drag the big screen, in metres, where the project does not have it further still.</summary>
    private const float LeastWidth = 0.5f, MostWidth = 8, LeastDistance = 0.6f, MostDistance = 8;
    /// <summary>The most that is kept of either from run to run.</summary>
    private const float MostSaved = 1000;
    /// <summary>How wide and how far away the player last left the big screen, kept from run to run; 0 as the project has it.</summary>
    private static readonly FloatCVar SavedWidth = new("xr.screen_width", 0, "How wide the big screen is in a headset, in metres; 0 as the game has it", CVarFlags.Save, 0, MostSaved);
    private static readonly FloatCVar SavedDistance = new("xr.screen_distance", 0, "How far away the big screen is in a headset, in metres; 0 as the game has it", CVarFlags.Save, 0, MostSaved);

    /// <summary>How fast a stick pushed all the way moves and sizes a held screen, in shares a second.</summary>
    private const float StickRate = 0.8f;
    /// <summary>How much of the way back a gliding panel goes in a second, as an exponential's rate, and the share of the
    /// way at which it has arrived.</summary>
    private const float GlideRate = 5, Arrived = 0.05f;
    /// <summary>The handle's gap under the screen, its size, and how far around it a hand still takes hold, in metres for a
    /// screen a metre wide.</summary>
    private const float HandleGap = 0.03f, HandleWidth = 0.2f, HandleHeight = 0.012f, HandleReach = 0.03f;
    /// <summary>The screen cannot be dragged straight overhead or underfoot.</summary>
    private const float SteepestPitch = 1.2f;

    /// <summary>Where the player's eyes were as the big screen was placed, which it is carried round.</summary>
    private Vector3 _seat;
    private float _yaw, _pitch;
    private bool _placed, _gliding;
    /// <summary>From where the holding hand points to the screen's middle, in yaw and pitch, as it was taken hold of.</summary>
    private Vector2 _heldOffset;

    /// <summary>Whether it is the big screen of a 2D game rather than a 3D game's panel.</summary>
    public bool IsBig { get; private set; } = true;
    public bool IsHeld { get; private set; }
    public float Distance { get; private set; } = settings.ScreenDistance;
    public Vector3 Middle { get; private set; }
    public Quaternion Rotation { get; private set; } = Quaternion.Identity;
    /// <summary>In metres, of the shape of the picture it shows.</summary>
    public Vector2 Size { get; private set; }

    public Vector3 Right => Vector3.Transform(Vector3.UnitX, Rotation);
    public Vector3 Up => Vector3.Transform(Vector3.UnitY, Rotation);
    public Posef Pose => new() { Position = Middle, Orientation = Rotation };

    public Vector3 HandleMiddle => Middle - Up * (Size.Y / 2 + HandleGap * Size.X);
    public Vector2 HandleSize => new Vector2(HandleWidth, HandleHeight) * Size.X;

    /// <summary>Becomes the big screen or the panel, and is placed afresh when it was the other.</summary>
    public void Become(bool big)
    {
        if (big == IsBig && _placed) return;
        IsBig = big;
        var width = big ? SavedOr(SavedWidth, settings.ScreenWidth, MostWidth) : settings.InterfaceWidth;
        Size = new Vector2(width, width * settings.ScreenPixelsDown / settings.ScreenPixelsAcross);
        Distance = big ? SavedOr(SavedDistance, settings.ScreenDistance, MostDistance) : settings.InterfaceDistance;
        (_placed, _gliding, IsHeld) = (false, false, false);
    }

    private static float SavedOr(FloatCVar saved, float projects, float most) => saved.Value > 0 ? Math.Min(saved.Value, Math.Max(most, projects)) : projects;

    /// <summary><paramref name="size"/> within the bounds, or as far past them as the project has it.</summary>
    private static float Held(float size, float least, float most, float projects) => Math.Clamp(size, Math.Min(least, projects), Math.Max(most, projects));

    /// <summary>Puts the screen or the panel in front of the head at the next <see cref="Follow"/>.</summary>
    public void PlaceAgain() => _placed = false;

    /// <summary>The screen where it belongs this frame, <paramref name="seconds"/> after the last.</summary>
    public void Follow(in Posef head, float seconds)
    {
        if (IsBig)
        {
            if (!_placed)
            {
                var ahead = AheadOf(head);
                (_seat, _yaw, _pitch, _placed) = (head.Position, MathF.Atan2(-ahead.X, -ahead.Y), 0, true);
            }
            Rotation = Quaternion.CreateFromYawPitchRoll(_yaw, _pitch, 0);
            Middle = _seat + Vector3.Transform(new Vector3(0, 0, -Distance), Rotation);
            return;
        }
        var wanted = BeforeTheHead(head);
        if (!_placed)
        {
            (_placed, Middle) = (true, wanted);
        }
        else
        {
            var away = Vector3.Distance(Middle, wanted);
            var turned = 2 * settings.InterfaceDistance * MathF.Sin(float.DegreesToRadians(settings.InterfaceTurn) / 2);
            if (away > Math.Min(turned, settings.InterfaceReach + settings.InterfaceDistance)) _gliding = true;
            if (_gliding)
            {
                Middle = Vector3.Lerp(Middle, wanted, 1 - MathF.Exp(-GlideRate * seconds));
                _gliding = away > Arrived * settings.InterfaceDistance;
            }
        }
        Rotation = Facing(head.Position - Middle);
    }

    /// <summary>Takes hold of the big screen where <paramref name="aim"/> points at its handle; false elsewhere.</summary>
    public bool TryHold(in Posef aim)
    {
        if (!IsBig || !OnHandle(aim)) return false;
        _heldOffset = new Vector2(_yaw, _pitch) - AnglesOf(aim);
        return IsHeld = true;
    }

    /// <summary>The held screen after the hand: around the player as it points, nearer and further as its stick is pushed
    /// up and down, and larger and smaller as it is pushed right and left.</summary>
    public void Drag(in Posef aim, Vector2 stick, float seconds)
    {
        var angles = AnglesOf(aim) + _heldOffset;
        (_yaw, _pitch) = (angles.X, Math.Clamp(angles.Y, -SteepestPitch, SteepestPitch));
        Distance = Held(Distance * MathF.Exp(stick.Y * StickRate * seconds), LeastDistance, MostDistance, settings.ScreenDistance);
        Size *= Held(Size.X * MathF.Exp(stick.X * StickRate * seconds), LeastWidth, MostWidth, settings.ScreenWidth) / Size.X;
    }

    /// <summary>Lets go of the held screen, keeping its size and distance for the next time.</summary>
    public void LetGo()
    {
        IsHeld = false;
        (SavedWidth.Value, SavedDistance.Value) = (Size.X, Distance);
    }

    /// <summary>Whether <paramref name="aim"/> points at the handle, or close enough to take hold of it.</summary>
    public bool OnHandle(in Posef aim)
    {
        if (!IsBig || !TryMeetPlane(aim, out var met, out _)) return false;
        var from = met - HandleMiddle;
        var reach = HandleSize / 2 + new Vector2(HandleReach * Size.X);
        return Math.Abs(Vector3.Dot(from, Right)) <= reach.X && Math.Abs(Vector3.Dot(from, Up)) <= reach.Y;
    }

    /// <summary>Where on the screen <paramref name="aim"/> points, from its top left (0, 0) to its bottom right (1, 1), and
    /// how far that is; false off the screen.</summary>
    public bool TryPoint(in Posef aim, out Vector2 share, out float distance)
    {
        share = default;
        if (!TryMeetPlane(aim, out var met, out distance)) return false;
        var from = met - Middle;
        share = new Vector2(0.5f + Vector3.Dot(from, Right) / Size.X, 0.5f - Vector3.Dot(from, Up) / Size.Y);
        return share is { X: >= 0 and <= 1, Y: >= 0 and <= 1 };
    }

    /// <summary>Where the ray meets the screen's plane from the side it is seen from.</summary>
    private bool TryMeetPlane(in Posef aim, out Vector3 met, out float distance)
    {
        var way = Vector3.Transform(-Vector3.UnitZ, aim.Orientation);
        var facing = Vector3.Transform(Vector3.UnitZ, Rotation);
        var toward = Vector3.Dot(way, facing);
        distance = toward < 0 ? Vector3.Dot(Middle - aim.Position, facing) / toward : -1;
        met = aim.Position + way * distance;
        return distance > 0;
    }

    private Vector3 BeforeTheHead(in Posef head)
    {
        var ahead = AheadOf(head);
        return head.Position + new Vector3(ahead.X, 0, ahead.Y) * settings.InterfaceDistance - Vector3.UnitY * settings.InterfaceDrop;
    }

    /// <summary>The way the head faces over the floor, as x and z.</summary>
    private Vector2 AheadOf(in Posef head)
    {
        var way = Vector3.Transform(-Vector3.UnitZ, head.Orientation);
        var level = new Vector2(way.X, way.Z);
        // Looking straight up or down faces no way: the screen stays on the side it was.
        if (level.LengthSquared() < XrHeadset.LeastLevelFacing) level = new Vector2(Middle.X - head.Position.X, Middle.Z - head.Position.Z);
        return level.LengthSquared() < XrHeadset.LeastLevelFacing ? -Vector2.UnitY : Vector2.Normalize(level);
    }

    /// <summary>The rotation that turns a screen's front along <paramref name="toViewer"/>, level.</summary>
    private static Quaternion Facing(Vector3 toViewer) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(toViewer.X, toViewer.Z));

    private static Vector2 AnglesOf(in Posef aim)
    {
        var way = Vector3.Transform(-Vector3.UnitZ, aim.Orientation);
        return new Vector2(MathF.Atan2(-way.X, -way.Z), MathF.Asin(Math.Clamp(way.Y, -1, 1)));
    }
}
