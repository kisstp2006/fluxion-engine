// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

public enum InputBindingKind : byte { Key, MouseButton, PadButton, PadAxis }

/// <summary>Which way a controller's axis is pushed: left and up are negative on a stick; a trigger only goes the
/// positive way.</summary>
public enum AxisDirection : byte { Positive, Negative }

/// <summary>Which hand is on an input: the keyboard and the mouse, or a controller.</summary>
public enum InputDevice : byte { Keyboard, Pad }

/// <summary>One input that sets an action off: a key, a mouse button, a controller's button, or one way of one of
/// its axes. Made with <see cref="OfKey"/> and the others; two bindings of the same input are equal.</summary>
public readonly record struct InputBinding
{
    /// <summary>Any controller, rather than the one in a slot.</summary>
    public const int AnyPad = -1;
    /// <summary>The headset's two hand controllers, whichever slot they are in.</summary>
    public const int HeadsetPad = -2;

    public InputBindingKind Kind { get; private init; }
    public Key Key { get; private init; }
    /// <summary>The key at this place on a US layout, whatever the player's layout is: what WASD wants. False is the
    /// key the player's layout puts this letter on, wherever that is.</summary>
    public bool Physical { get; private init; }
    public MouseButton MouseButton { get; private init; }
    public GamepadButton PadButton { get; private init; }
    public GamepadAxis PadAxis { get; private init; }
    public AxisDirection Direction { get; private init; }
    /// <summary>The controller's slot, from nought, <see cref="AnyPad"/> or <see cref="HeadsetPad"/>.</summary>
    public int Pad { get; private init; }

    public static InputBinding OfKey(Key key, bool physical = true) =>
        new() { Kind = InputBindingKind.Key, Key = key, Physical = physical, Pad = AnyPad };

    public static InputBinding OfMouseButton(MouseButton button) =>
        new() { Kind = InputBindingKind.MouseButton, MouseButton = button, Pad = AnyPad };

    public static InputBinding OfPadButton(GamepadButton button, int pad = AnyPad) =>
        new() { Kind = InputBindingKind.PadButton, PadButton = button, Pad = pad };

    public static InputBinding OfPadAxis(GamepadAxis axis, AxisDirection direction = AxisDirection.Positive, int pad = AnyPad) =>
        new() { Kind = InputBindingKind.PadAxis, PadAxis = axis, Direction = direction, Pad = pad };

    /// <summary>The same input of one controller alone, of <see cref="AnyPad"/> or of <see cref="HeadsetPad"/>.</summary>
    public InputBinding WithPad(int pad) => this with { Pad = pad };

    public InputDevice Device => Kind is InputBindingKind.Key or InputBindingKind.MouseButton ? InputDevice.Keyboard : InputDevice.Pad;

    // ---- In a file

    private const string HeadsetPadName = "headset";

    /// <summary>Writes it as <c>project.fluxion</c> has the inputs of an action: <c>{ "type": "key", "key": "space" }</c>.</summary>
    public void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        switch (Kind)
        {
            case InputBindingKind.Key:
                writer.WriteString("type", "key");
                writer.WriteString("key", EnumNames<Key>.Name(Key));
                if (!Physical) writer.WriteBoolean("physical", false);
                break;
            case InputBindingKind.MouseButton:
                writer.WriteString("type", "mouse_button");
                writer.WriteString("button", EnumNames<MouseButton>.Name(MouseButton));
                break;
            case InputBindingKind.PadButton:
                writer.WriteString("type", "pad_button");
                writer.WriteString("button", EnumNames<GamepadButton>.Name(PadButton));
                break;
            case InputBindingKind.PadAxis:
                writer.WriteString("type", "pad_axis");
                writer.WriteString("axis", EnumNames<GamepadAxis>.Name(PadAxis));
                if (Direction == AxisDirection.Negative) writer.WriteString("direction", "negative");
                break;
        }
        if (Pad == HeadsetPad) writer.WriteString("pad", HeadsetPadName);
        else if (Pad != AnyPad) writer.WriteNumber("pad", Pad);
        writer.WriteEndObject();
    }

    /// <summary>Reads what <see cref="Write"/> wrote.</summary>
    /// <returns>False where the file names an input that this version of the engine does not know.</returns>
    public static bool TryRead(JsonElement element, out InputBinding read)
    {
        try
        {
            read = Read(element);
            return true;
        }
        catch (Exception wrong) when (wrong is FormatException or KeyNotFoundException or InvalidOperationException)
        {
            read = default;
            return false;
        }
    }

    internal static InputBinding Read(JsonElement element)
    {
        var pad = !element.TryGetProperty("pad", out var padElement) ? AnyPad
            : padElement.ValueKind != JsonValueKind.String ? padElement.GetInt32()
            : padElement.ValueEquals(HeadsetPadName) ? HeadsetPad
            : throw new FormatException($"no controller is called '{padElement.GetString()}'");
        var type = element.GetProperty("type").GetString();
        return type switch
        {
            "key" => OfKey(EnumNames<Key>.Parse(Text(element, "key")), !element.TryGetProperty("physical", out var physical) || physical.GetBoolean()),
            "mouse_button" => OfMouseButton(EnumNames<MouseButton>.Parse(Text(element, "button"))),
            "pad_button" => OfPadButton(EnumNames<GamepadButton>.Parse(Text(element, "button")), pad),
            "pad_axis" => OfPadAxis(EnumNames<GamepadAxis>.Parse(Text(element, "axis")),
                                     element.TryGetProperty("direction", out var direction) && direction.GetString() == "negative" ? AxisDirection.Negative : AxisDirection.Positive, pad),
            _ => throw new FormatException($"no input binding is of type \"{type}\""),
        };

        static string Text(JsonElement element, string field) => element.GetProperty(field).GetString() ?? "";
    }

    // ---- What it is called

    /// <summary>What a player reads it as: "Space", "Left Mouse", "Pad A", "Left Stick Left", and which controller
    /// when it is one's alone.</summary>
    public override string ToString() => Kind switch
    {
        InputBindingKind.Key => InputNames.KeyDisplayName(Key),
        InputBindingKind.MouseButton => MouseButton switch
        {
            MouseButton.Left => "Left Mouse",
            MouseButton.Right => "Right Mouse",
            MouseButton.Middle => "Middle Mouse",
            _ => $"Mouse {(int)MouseButton + 1}",
        },
        InputBindingKind.PadButton => PadButtonName(PadButton) + PadSuffix(),
        _ => PadAxisName(PadAxis, Direction) + PadSuffix(),
    };

    private string PadSuffix() => Pad switch
    {
        AnyPad => "",
        HeadsetPad => " (headset)",
        _ => $" (pad {Pad + 1})",
    };

    private static string PadButtonName(GamepadButton button) => button switch
    {
        GamepadButton.LeftBumper => "Pad LB",
        GamepadButton.RightBumper => "Pad RB",
        GamepadButton.LeftThumb => "Pad LS",
        GamepadButton.RightThumb => "Pad RS",
        GamepadButton.DpadUp => "Pad Up",
        GamepadButton.DpadRight => "Pad Right",
        GamepadButton.DpadDown => "Pad Down",
        GamepadButton.DpadLeft => "Pad Left",
        _ => "Pad " + button,
    };

    private static string PadAxisName(GamepadAxis axis, AxisDirection direction)
    {
        var negative = direction == AxisDirection.Negative;
        return axis switch
        {
            GamepadAxis.LeftX => negative ? "Left Stick Left" : "Left Stick Right",
            GamepadAxis.LeftY => negative ? "Left Stick Up" : "Left Stick Down",
            GamepadAxis.RightX => negative ? "Right Stick Left" : "Right Stick Right",
            GamepadAxis.RightY => negative ? "Right Stick Up" : "Right Stick Down",
            GamepadAxis.LeftTrigger => "Left Trigger",
            _ => "Right Trigger",
        };
    }
}

/// <summary>The names keys, buttons and axes have in an input map file, in lower case with underscores:
/// <c>left_shift</c>, <c>kp_7</c>, <c>f5</c>, <c>0</c>, <c>dpad_up</c>.</summary>
internal static class InputNames
{
    private const string KeypadPrefix = "kp_";

    public static string KeyDisplayName(Key key)
    {
        if (!Enum.IsDefined(key) || key == Key.Unknown) return $"Key {(int)key}";
        var name = EnumNames<Key>.Name(key);
        var display = new StringBuilder();
        if (name.StartsWith(KeypadPrefix, StringComparison.Ordinal))
        {
            display.Append("Keypad ");
            name = name[KeypadPrefix.Length..];
        }
        var first = true;
        foreach (var word in name.Split('_'))
        {
            if (!first) display.Append(' ');
            first = false;
            display.Append(char.ToUpperInvariant(word[0])).Append(word.AsSpan(1));
        }
        return display.ToString();
    }

    /// <summary>A C# enum name as a file has it: words lower case, joined by an underscore, and a number its own
    /// word unless it follows a single letter (<c>F5</c> is <c>f5</c>, <c>Kp7</c> is <c>kp_7</c>). The digit keys
    /// <c>D0</c> to <c>D9</c> are their digit.</summary>
    public static string SnakeName(string pascalName)
    {
        const int DigitKeyNameLength = 2;
        if (pascalName.Length == DigitKeyNameLength && pascalName[0] == 'D' && char.IsAsciiDigit(pascalName[1])) return pascalName[1..];
        var snake = new StringBuilder(pascalName.Length + 4);
        var wordStart = 0;
        for (var index = 0; index < pascalName.Length; index++)
        {
            var character = pascalName[index];
            var startsWord = index > 0 && (char.IsAsciiLetterUpper(character) ||
                                           (char.IsAsciiDigit(character) && !char.IsAsciiDigit(pascalName[index - 1]) && index - wordStart > 1));
            if (startsWord)
            {
                snake.Append('_');
                wordStart = index;
            }
            snake.Append(char.ToLowerInvariant(character));
        }
        return snake.ToString();
    }
}

/// <summary>An enum's values by their file names, both ways.</summary>
internal static class EnumNames<TEnum> where TEnum : struct, Enum
{
    private static readonly Dictionary<TEnum, string> Names = [];
    private static readonly Dictionary<string, TEnum> Values = new(StringComparer.Ordinal);

    static EnumNames()
    {
        foreach (var value in Enum.GetValues<TEnum>())
        {
            var name = InputNames.SnakeName(value.ToString());
            Names[value] = name;
            Values[name] = value;
        }
    }

    public static string Name(TEnum value) => Names.TryGetValue(value, out var name) ? name : Convert.ToInt64(value).ToString();

    public static TEnum Parse(string name) =>
        Values.TryGetValue(name, out var value) ? value : throw new FormatException($"no {typeof(TEnum).Name} is called \"{name}\"");
}
