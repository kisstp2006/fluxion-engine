// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

/// <summary>Everything that moves one axis (two keys, a second two, a controller's stick and two of its buttons) as
/// plain numbers, so it can live in a component and in a save, laid out as the Zig engine's. Read with
/// <see cref="InputManager.AxisOf"/>.
/// <code>
/// Move = AxisBinding.Keys(Key.W, Key.S).WithPadY(0);   // spawn
/// speed.Y = input.AxisOf(paddle.Move) * paddle.Speed;   // drive
/// </code></summary>
public struct AxisBinding
{
    /// <summary>No key: <see cref="Key.Unknown"/>'s number, which is never down.</summary>
    public const int NoKey = (int)Key.Unknown;
    /// <summary>Every connected controller at once.</summary>
    public const byte AnyPad = byte.MaxValue;
    /// <summary>No axis or button: past the end of both lists, so an out-of-range number read from a file means the
    /// same.</summary>
    public const byte NoPadInput = byte.MaxValue;

    [InlineArray(KeysPerEnd)]
    public struct KeyPair
    {
        private int _element;
    }

    /// <summary>Two keys may push each way: WASD and the arrows.</summary>
    public const int KeysPerEnd = 2;

    /// <summary>The keys that push towards -1, as <see cref="Key"/>'s numbers.</summary>
    public KeyPair Negative;
    /// <summary>The keys that push towards 1.</summary>
    public KeyPair Positive;
    /// <summary>Which controller slot, or <see cref="AnyPad"/>.</summary>
    public byte Pad;
    /// <summary>Which of its axes, as <see cref="GamepadAxis"/>'s number, or <see cref="NoPadInput"/>.</summary>
    public byte PadAxis;
    /// <summary>Which of its buttons push towards -1 and towards 1, as <see cref="GamepadButton"/>'s numbers.</summary>
    public byte PadNegative;
    public byte PadPositive;

    /// <summary>Nothing bound.</summary>
    public static AxisBinding None
    {
        get
        {
            var binding = new AxisBinding { Pad = AnyPad, PadAxis = NoPadInput, PadNegative = NoPadInput, PadPositive = NoPadInput };
            for (var index = 0; index < KeysPerEnd; index++) binding.Negative[index] = binding.Positive[index] = NoKey;
            return binding;
        }
    }

    /// <summary>Two keys: the first pushes towards -1, the second towards 1.</summary>
    public static AxisBinding Keys(Key negative, Key positive)
    {
        var binding = None;
        binding.Negative[0] = (int)negative;
        binding.Positive[0] = (int)positive;
        return binding;
    }

    /// <summary>A second pair of keys on the same axis.</summary>
    public readonly AxisBinding OrKeys(Key negative, Key positive)
    {
        var binding = this;
        binding.Negative[1] = (int)negative;
        binding.Positive[1] = (int)positive;
        return binding;
    }

    /// <summary>The left stick's horizontal axis and the d-pad's left and right.</summary>
    public readonly AxisBinding WithPadX(byte slot = AnyPad) => WithPad(slot, GamepadAxis.LeftX, GamepadButton.DpadLeft, GamepadButton.DpadRight);

    /// <summary>The left stick's vertical axis and the d-pad's up and down. Up is -1, as with the world's y.</summary>
    public readonly AxisBinding WithPadY(byte slot = AnyPad) => WithPad(slot, GamepadAxis.LeftY, GamepadButton.DpadUp, GamepadButton.DpadDown);

    private readonly AxisBinding WithPad(byte slot, GamepadAxis axis, GamepadButton negative, GamepadButton positive)
    {
        var binding = this;
        binding.Pad = slot;
        binding.PadAxis = (byte)axis;
        binding.PadNegative = (byte)negative;
        binding.PadPositive = (byte)positive;
        return binding;
    }
}
