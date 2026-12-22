// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>
/// The game's flat layers in the headset: a 2D game on a big screen in a dim room, a 3D game's interface on a panel in
/// front of the player, and the hands as the mouse on either. The game draws them as it does for the monitor, into a
/// picture of its own size.
/// </summary>
internal sealed class XrFlatLayers(GameApplication application, XrSettings settings) : IDisposable
{
    /// <summary>The ring where a hand points: its radius and thickness as shares of the picture's height.</summary>
    private const float RingRadius = 0.014f, RingThickness = 0.0035f;
    /// <summary>The floor's height in the seated play space, whose origin is at the eyes, and in the standing one.</summary>
    private const float SeatedFloor = -XrHeadset.GuessedEyeHeight;
    /// <summary>How long a hand's line is where it points past the screen, and how bright a hand that points and one that
    /// does not are.</summary>
    private const float LineReach = 5, PointingLight = 1, RestingLight = 0.35f;
    private const float HandleRests = 0.4f, HandlePointedAt = 1, HandleHeld = 1.6f;

    private readonly CommandList _commands = new(capacity: 16);
    private readonly XrPicture<ScreenBlock> _picture = new("screen");
    /// <summary>One for each eye, whose blocks are both read by the same frame.</summary>
    private readonly XrPicture<RoomBlock>[] _rooms = [new("room"), new("room")];

    /// <summary>Whether the game had the focus since the session began.</summary>
    private bool _worn;

    public XrScreen Screen { get; } = new(settings);
    public XrPointer Pointer { get; } = new(application, settings);

    /// <summary>Whether the flat layers are shown this frame.</summary>
    public bool Shown { get; private set; }

    /// <summary>Places the screen and moves the mouse for the frame <paramref name="headset"/> has begun; the game draws a
    /// 3D world where <paramref name="surrounded"/>. Called before the game hears the frame's input.</summary>
    public void Begin(XrHeadset headset, bool surrounded, float seconds)
    {
        var graphics = application.Graphics!;
        Shown = headset.IsRunning && (!surrounded || settings.ShowInterface);
        if (!Shown)
        {
            End();
            return;
        }
        graphics.DrawFlatApart((uint)settings.ScreenPixelsAcross, (uint)settings.ScreenPixelsDown).Opaque = !surrounded;
        Screen.Become(big: !surrounded);
        // Until the headset is first worn it lies where the player left it, which is no place to put a screen by.
        if (!_worn && headset.State == SessionState.Focused)
        {
            _worn = true;
            Screen.PlaceAgain();
        }
        Screen.Follow(headset.Head, seconds);
        Pointer.Update(headset, Screen, seconds);
    }

    /// <summary>The flat layers go back into the window and the hands let go of the mouse.</summary>
    public void End()
    {
        Shown = _worn = false;
        Pointer.LetGo();
        application.Graphics?.DrawFlatInWindow();
    }

    /// <summary>Draws the picture the game drew into the headset's screen, for <see cref="XrHeadset.EndFrame"/> to show.</summary>
    public void DrawScreen(XrHeadset headset)
    {
        var graphics = application.Graphics!;
        if (!Shown || graphics.Flat is not { } flat) return;
        var image = headset.BeginScreen(flat.Width, flat.Height);
        if (image.IsNone) return;
        // Over a 3D world the ring is seen only where the interface has something to point at.
        var ringed = Pointer.OnScreen && !Screen.IsHeld && (Screen.IsBig || application.Input.PointerHandled);
        var block = new ScreenBlock
        {
            SizeAndPointer = new Vector4(flat.Width, flat.Height, Pointer.At.X, Pointer.At.Y),
            Ring = new Vector4(RingRadius * flat.Height, RingThickness * flat.Height, ringed ? 1 : 0, KeepsEncoded(headset.EyeFormat) ? 1 : 0),
        };
        _commands.Clear();
        _picture.Draw(graphics, _commands, image, headset.EyeFormat, block, flat.Texture);
        graphics.Device.Submit(_commands);
    }

    /// <summary>Draws the dim room into both eyes, for a game with no 3D world.</summary>
    public void DrawRoom(XrHeadset headset, XrFloor floor)
    {
        var graphics = application.Graphics!;
        _commands.Clear();
        for (var eye = 0; eye < XrHeadset.EyeCount; eye++)
        {
            ref readonly var seen = ref headset.Eye(eye);
            var rotation = headset.Head.Orientation * seen.Rotation;
            var (left, right, up, down) = (MathF.Tan(seen.Lens.Left), MathF.Tan(seen.Lens.Right), MathF.Tan(seen.Lens.Up), MathF.Tan(seen.Lens.Down));
            var pointing = headset.Hand(Pointer.Hand);
            var light = Screen.IsHeld ? HandleHeld : pointing.AimTracked && Screen.OnHandle(pointing.Aim) ? HandlePointedAt : HandleRests;
            var block = new RoomBlock
            {
                Eye = new Vector4(headset.Head.Position + Vector3.Transform(seen.Position, headset.Head.Orientation), 0),
                Right = new Vector4(Vector3.Transform(Vector3.UnitX, rotation), 0),
                Up = new Vector4(Vector3.Transform(Vector3.UnitY, rotation), 0),
                Forward = new Vector4(Vector3.Transform(-Vector3.UnitZ, rotation), 0),
                Lens = new Vector4(left, right, up, down),
                Screen = new Vector4(Screen.Middle, 0),
                ScreenRight = new Vector4(Screen.Right * Screen.Size.X / 2, 0),
                ScreenUp = new Vector4(Screen.Up * Screen.Size.Y / 2, 0),
                Handle = new Vector4(Screen.HandleMiddle, 0),
                HandleShape = new Vector4(Screen.HandleSize / 2, light, floor == XrFloor.Seated ? SeatedFloor : 0),
                Output = new Vector4(KeepsEncoded(headset.EyeFormat) ? 1 : 0, (right - left) / seen.Width, 0, 0),
            };
            for (var hand = XrHand.Left; hand <= XrHand.Right; hand++)
            {
                var held = headset.Hand(hand);
                if (!held.AimTracked) continue;
                var reach = Screen.TryPoint(held.Aim, out _, out var distance) ? distance : LineReach;
                block.HandFrom[(int)hand] = new Vector4(held.Aim.Position, hand == Pointer.Hand ? PointingLight : RestingLight);
                block.HandTo[(int)hand] = new Vector4(held.Aim.Position + Vector3.Transform(-Vector3.UnitZ, held.Aim.Orientation) * reach, 0);
            }
            _rooms[eye].Draw(graphics, _commands, seen.Color, headset.EyeFormat, block);
        }
        graphics.Device.Submit(_commands);
    }

    /// <summary>Whether an image keeps colours as they are given, so that they must be encoded for the headset.</summary>
    private static bool KeepsEncoded(Format format) => format is not (Format.Rgba8UnormSrgb or Format.Bgra8UnormSrgb);

    public void Dispose()
    {
        application.Graphics?.DrawFlatInWindow();
        _picture.Dispose();
        foreach (var room in _rooms) room.Dispose();
    }

    /// <summary>The block screen.fxs reads.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ScreenBlock
    {
        public Vector4 SizeAndPointer, Ring;
    }

    /// <summary>The block room.fxs reads.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct RoomBlock
    {
        public Vector4 Eye, Right, Up, Forward, Lens, Screen, ScreenRight, ScreenUp, Handle, HandleShape;
        public PerHand HandFrom, HandTo;
        public Vector4 Output;
    }

    [InlineArray(XrControllers.HandCount)]
    private struct PerHand
    {
        private Vector4 _first;
    }
}
