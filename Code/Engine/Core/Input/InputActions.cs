// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics.Contracts;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

/// <summary>An action as a project file holds it: a name, the inputs that set it off, and how far a stick or a
/// trigger has to go before it counts.</summary>
public sealed record InputActionDefinition(string Name, InputBinding[] Bindings, float Deadzone = InputAction.DefaultDeadzone)
    : ISettingValue<InputActionDefinition>
{
    static bool ISettingValue<InputActionDefinition>.TryReadSetting(JsonElement value, [NotNullWhen(true)] out InputActionDefinition? read)
    {
        try
        {
            read = InputActions.ReadAction(value);
        }
        catch (Exception wrong) when (wrong is FormatException or KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            read = null;
        }
        return read is { Name.Length: > 0 };
    }

    static void ISettingValue<InputActionDefinition>.WriteSetting(Utf8JsonWriter writer, InputActionDefinition value) =>
        InputActions.WriteAction(writer, value.Name, value.Bindings, value.Deadzone);
}

/// <summary>A binding as the frame's loop reads it: what it reads already turned into a bit or an index.</summary>
internal readonly struct CompiledBinding
{
    /// <summary>No key, button or axis there is: a binding that reads nothing.</summary>
    public const int NoSource = -1;

    public CompiledBinding(in InputBinding binding)
    {
        Kind = binding.Kind;
        Physical = binding.Physical;
        Direction = binding.Direction;
        Pad = binding.Pad;
        Source = binding.Kind switch
        {
            InputBindingKind.Key => KeyBits.TryIndex(binding.Key, out var index) ? index : NoSource,
            InputBindingKind.MouseButton => (uint)binding.MouseButton < Mouse.ButtonCount ? 1 << (int)binding.MouseButton : NoSource,
            InputBindingKind.PadButton => (uint)binding.PadButton < Gamepads.ButtonCount ? 1 << (int)binding.PadButton : NoSource,
            _ => (uint)binding.PadAxis < Gamepads.AxisCount ? (int)binding.PadAxis : NoSource,
        };
    }

    public readonly InputBindingKind Kind;
    public readonly bool Physical;
    public readonly AxisDirection Direction;
    /// <summary>A key's bit index, a mouse or pad button's bit, or an axis's index; <see cref="NoSource"/> for
    /// none.</summary>
    public readonly int Source;
    public readonly int Pad;
}

/// <summary>Where an action is this frame; worked out by <see cref="InputManager"/>.</summary>
internal struct ActionState
{
    public bool Down, Pressed, Released, FixedPressed, FixedReleased;
    public float Strength, StrengthOffKeys;
    /// <summary>What <see cref="InputAction.Press"/> holds it at, or nought.</summary>
    public float Forced;
    /// <summary>Whether an on-screen touch button holds it, apart from keys and <see cref="InputAction.Press"/>.</summary>
    public bool TouchHeld;
}

/// <summary>One of the game's actions: <c>jump</c>, <c>move_left</c>, <c>pause</c>. It is down while any of its
/// inputs is: letting go of one of two keys held does not let go of it, and pressing the second is no new press.
/// Keep the object rather than asking by name each frame: a script keeps its handle.</summary>
[GraphNode("", "Input", Icon = "keyboard")]
public sealed class InputAction : IScriptHandle<InputAction>
{
    public const float DefaultDeadzone = 0.5f;
    private const float MaxDeadzone = 0.99f;
    /// <summary>The least a press from code holds an action at, so that it is down.</summary>
    private const float MinForcedStrength = 0.001f;

    internal readonly List<InputBinding> BindingList = [];
    /// <summary>Its inputs as the game has them, without <see cref="PlayerBindings"/>' changes.</summary>
    private readonly List<InputBinding> _given = [];
    internal ActionState State;
    /// <summary>Where its bindings are in <see cref="InputActions.Compiled"/>.</summary>
    internal int FirstBinding, BindingCount;
    private InputManager? _input;
    private InputActions? _set;
    private float _deadzone = DefaultDeadzone;

    internal InputAction(InputManager input, InputActions set, string name)
    {
        _input = input;
        _set = set;
        Name = name;
    }

    [ScriptApi, GraphNode("Action name", "Input", Icon = "tag")] public string Name { get; internal set; }

    /// <summary>What a script holds it by: its place among every action its set has made, which no other takes.</summary>
    public ulong Handle { get; internal set; }

    static InputAction IScriptHandle<InputAction>.FromHandle(ulong handle) => ApiCall.Current<GameWorld>().Input.Actions.Held(handle);

    /// <summary>From nought to just under one; keys and buttons are down or not.</summary>
    public float Deadzone
    {
        get => _deadzone;
        set
        {
            _deadzone = float.IsNaN(value) ? DefaultDeadzone : Math.Clamp(value, 0, MaxDeadzone);
            _input?.ActionsChanged();
        }
    }

    public IReadOnlyList<InputBinding> Bindings => BindingList;

    /// <summary>False once the action is taken out of its set.</summary>
    [ScriptApi, GraphNode("Action is valid", "Input", Icon = "eye")] public bool Alive => _input != null;

    [ScriptApi, GraphNode("Action is down", "Input", Icon = "keyboard", Words = "pressed")] public bool IsDown => State.Down;

    /// <summary>From nought to one: one for a key, and for a stick or a trigger how far past the dead zone.</summary>
    [ScriptApi, GraphNode("Action strength", "Input", Icon = "gauge", Words = "strength")] public float Strength => State.Strength;

    /// <summary>The same without what the keyboard gives: what an interface moves by while its keys are for
    /// typing.</summary>
    public float StrengthOffKeys => State.StrengthOffKeys;

    /// <summary>Whether it went down this frame, or since the last fixed step in a fixed system.</summary>
    [ScriptApi, GraphNode("Action was just pressed", "Input", Icon = "keyboard")] public bool JustPressed => _input?.Clock == InputClock.Fixed ? State.FixedPressed : State.Pressed;

    [ScriptApi, GraphNode("Action was just released", "Input", Icon = "keyboard", Words = "released")] public bool JustReleased => _input?.Clock == InputClock.Fixed ? State.FixedReleased : State.Released;

    /// <summary>Two actions as one axis, from -1 to 1.</summary>
    [ScriptApi, GraphNode("Axis of given actions", "Input", Icon = "expandWidth", Words = "axis")] public static float Axis(InputAction negative, InputAction positive) => positive.Strength - negative.Strength;

    /// <summary>Four actions as a direction no longer than one, up negative as the world's y is: what a character
    /// walks by.</summary>
    [ScriptApi, GraphNode("Direction of given actions", "Input", Icon = "directions", Words = "vector")] public static Vector2 Vector(InputAction left, InputAction right, InputAction up, InputAction down)
    {
        var toward = new Vector2(Axis(left, right), Axis(up, down));
        var length = toward.Length();
        return length > 1 ? toward / length : toward;
    }

    /// <summary>One more input, given by the game; one it has given already is not added twice. Says whether it was added.
    /// What the player chooses goes to <see cref="InputActions.Player"/>, which keeps it: where the player has another in the
    /// place of <paramref name="binding"/>, that one is what the action gets.</summary>
    public bool Bind(InputBinding binding)
    {
        if (_given.Contains(binding)) return false;
        _given.Add(binding);
        ApplyPlayer();
        return true;
    }

    /// <summary>Takes away an input the game gave; false for one it did not. The player's own stay.</summary>
    public bool Unbind(InputBinding binding)
    {
        if (!_given.Remove(binding)) return false;
        ApplyPlayer();
        return true;
    }

    /// <summary>Takes away every input the game gave. The player's own stay.</summary>
    public void UnbindAll()
    {
        _given.Clear();
        ApplyPlayer();
    }

    /// <summary>Whether <paramref name="key"/> is one of its inputs: for what hears the keys as they come, their repeats too.</summary>
    public bool HasKey(in KeyData key)
    {
        foreach (var binding in BindingList)
            if (binding.Kind == InputBindingKind.Key && binding.Key == (binding.Physical ? key.Key : key.VirtualKey)) return true;
        return false;
    }

    private void BindingsChanged() => _set?.BindingsChanged();

    /// <summary>Holds the action down from code at <paramref name="strength"/>, what a button on a touch screen does,
    /// until <see cref="Release"/>. It goes down at once, with its edge, if nothing held it.</summary>
    [ScriptApi, GraphNode("Press action", "Input", Icon = "keyboard", Words = "hold simulate")] public void Press(float strength = 1)
    {
        State.Forced = float.IsNaN(strength) ? 1 : Math.Clamp(strength, MinForcedStrength, 1);
        _input?.Evaluate(this);
    }

    /// <summary>Lets go of what <see cref="Press"/> held. It comes up at once unless an input still holds it.</summary>
    [ScriptApi, GraphNode("Release action", "Input", Icon = "keyboard", Words = "release simulate")] public void Release()
    {
        State.Forced = 0;
        _input?.Evaluate(this);
    }

    /// <summary>Holds the touch-control input independently of keys and programmatic presses.</summary>
    public void SetTouchHeld(bool held)
    {
        if (State.TouchHeld == held) return;
        State.TouchHeld = held;
        _input?.Evaluate(this);
    }

    internal void Define(InputActionDefinition definition)
    {
        Deadzone = definition.Deadzone;
        _given.Clear();
        _given.AddRange(definition.Bindings.Distinct());
        ApplyPlayer();
    }

    /// <summary>The game's inputs with the player's changes on them.</summary>
    internal void ApplyPlayer()
    {
        if (_set is null) return;
        _set.Player.Apply(Name, _given, BindingList);
        BindingsChanged();
    }

    internal void Detach()
    {
        _input = null;
        _set = null;
        State = default;
    }

    /// <summary>What the player presses for it, in words: "Space", "Pad A". Its first input on what the player last
    /// used, the keyboard or a controller, or else its first; empty for one with none. For "Press E to open".</summary>
    public string Describe()
    {
        if (BindingList.Count == 0) return "";
        var device = _input?.LastDevice ?? InputDevice.Keyboard;
        foreach (var binding in BindingList)
            if (binding.Device == device) return binding.ToString();
        return BindingList[0].ToString();
    }

    public override string ToString() => Name;
}

/// <summary>The actions a running game has: the built-in ones for moving round an interface (see
/// <see cref="Builtin"/>), the project's over them, and what the game changed since. A project's action of a
/// built-in name takes its place. What the player chooses is <see cref="Player"/>'s, which is kept; <see cref="Write"/> and
/// <see cref="Read"/> hold every action, as they are, in an input map file.</summary>
public sealed class InputActions : IScriptCurrent<InputActions>
{
    /// <summary>The version <see cref="Write"/> puts at the top of a file, and <see cref="Read"/> takes.</summary>
    public const int FileVersion = 1;
    /// <summary>What a file calls the headset's controllers, where it names a controller by its slot's number.</summary>
    private const string HeadsetPadName = "headset";
    private const string VersionField = "fluxion_input_map";

    /// <summary>What an interface is moved round by. A key of <c>ui_next</c> with Shift held is <c>ui_previous</c> as well.</summary>
    public static readonly IReadOnlyList<InputActionDefinition> Builtin =
    [
        new("ui_accept", [InputBinding.OfKey(Key.Enter), InputBinding.OfKey(Key.KpEnter), InputBinding.OfKey(Key.Space), InputBinding.OfPadButton(GamepadButton.A)]),
        new("ui_cancel", [InputBinding.OfKey(Key.Escape), InputBinding.OfPadButton(GamepadButton.B)]),
        new("ui_left", [InputBinding.OfKey(Key.Left), InputBinding.OfPadButton(GamepadButton.DpadLeft), InputBinding.OfPadAxis(GamepadAxis.LeftX, AxisDirection.Negative)]),
        new("ui_right", [InputBinding.OfKey(Key.Right), InputBinding.OfPadButton(GamepadButton.DpadRight), InputBinding.OfPadAxis(GamepadAxis.LeftX)]),
        new("ui_up", [InputBinding.OfKey(Key.Up), InputBinding.OfPadButton(GamepadButton.DpadUp), InputBinding.OfPadAxis(GamepadAxis.LeftY, AxisDirection.Negative)]),
        new("ui_down", [InputBinding.OfKey(Key.Down), InputBinding.OfPadButton(GamepadButton.DpadDown), InputBinding.OfPadAxis(GamepadAxis.LeftY)]),
        new("ui_next", [InputBinding.OfKey(Key.Tab)]),
        new("ui_previous", []),
    ];

    private readonly InputManager _input;
    private readonly List<InputAction> _actions = [];
    private readonly Dictionary<string, InputAction> _byName = new(StringComparer.Ordinal);
    /// <summary>Every action made here, by handle less one; null for one taken out.</summary>
    private readonly List<InputAction?> _held = [];

    static InputActions IScriptCurrent<InputActions>.Current => ApiCall.Current<GameWorld>().Input.Actions;

    internal InputActions(InputManager input)
    {
        _input = input;
        Player = new PlayerBindings(this);
        Reset([]);
    }

    /// <summary>The player's own inputs, in the place of the game's: what a menu of keys sets.</summary>
    public PlayerBindings Player { get; }

    public int Count => _actions.Count;

    /// <summary>In order: the built-in ones, then the project's own.</summary>
    public List<InputAction>.Enumerator GetEnumerator() => _actions.GetEnumerator();

    /// <summary>The actions in place, for the input's loops: a span walks them without the list's shared generic
    /// enumerator.</summary>
    internal ReadOnlySpan<InputAction> All => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_actions);

    private CompiledBinding[] _compiled = [];
    private bool _compiledStale = true;

    /// <summary>Every action's edges of this frame forgotten.</summary>
    internal void ForgetFrameEdges()
    {
        foreach (var action in All)
        {
            action.State.Pressed = false;
            action.State.Released = false;
        }
    }

    /// <summary>Every action's edges since the last fixed step forgotten.</summary>
    internal void ForgetFixedEdges()
    {
        foreach (var action in All)
        {
            action.State.FixedPressed = false;
            action.State.FixedReleased = false;
        }
    }

    internal void BindingsChanged()
    {
        _compiledStale = true;
        _input.ActionsChanged();
    }

    /// <summary>Every action's bindings in one flat table, action after action, in the form the input reads them
    /// by: built again only when a binding or an action changes, so the frame's loop walks plain memory.</summary>
    internal ReadOnlySpan<CompiledBinding> Compiled
    {
        get
        {
            if (_compiledStale) Compile();
            return _compiled;
        }
    }

    private void Compile()
    {
        var total = 0;
        foreach (var action in _actions) total += action.BindingList.Count;
        if (_compiled.Length != total) _compiled = new CompiledBinding[total];
        var next = 0;
        foreach (var action in _actions)
        {
            action.FirstBinding = next;
            action.BindingCount = action.BindingList.Count;
            foreach (var binding in action.BindingList) _compiled[next++] = new CompiledBinding(binding);
        }
        _compiledStale = false;
    }

    [ScriptApi, GraphNode("Find action by name", "Input", Icon = "keyboard", Words = "find input key")] public InputAction? Find(string name) => _byName.GetValueOrDefault(name);

    /// <summary>The action called <paramref name="name"/>, without garbage; throws for none.</summary>
    private InputAction Named(ReadOnlySpan<char> name) =>
        _byName.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(name, out var action) ? action : throw NoneCalled(name);

    private static KeyNotFoundException NoneCalled(ReadOnlySpan<char> name) => new($"no input action is called \"{name}\"");

    // ---- By the name, for who keeps no action ------------------------------------------------------

    /// <summary>Whether the action is held down.</summary>
    [ScriptApi, Pure, GraphNode("Action is down (by name)", "Input", Icon = "keyboard", Words = "key button action pressed input", IsCommon = true)]
    public bool IsDown([GraphNode("Action")] ReadOnlySpan<char> action) => Named(action).IsDown;

    /// <summary>Whether it went down since the last frame, or in a fixed update since the last of those.</summary>
    [ScriptApi, Pure, GraphNode("Action was just pressed (by name)", "Input", Icon = "keyboard", Words = "key button action down input jump", IsCommon = true)]
    public bool JustPressed([GraphNode("Action")] ReadOnlySpan<char> action) => Named(action).JustPressed;

    [ScriptApi, Pure, GraphNode("Action was just released (by name)", "Input", Icon = "keyboard", Words = "key button action released up input")]
    public bool JustReleased([GraphNode("Action")] ReadOnlySpan<char> action) => Named(action).JustReleased;

    /// <summary>How far it is pressed, from 0 to 1.</summary>
    [ScriptApi, Pure, GraphNode("Action strength (by name)", "Input", Icon = "gauge", Words = "strength trigger analog action input")]
    public float Strength([GraphNode("Action")] ReadOnlySpan<char> action) => Named(action).Strength;

    /// <summary>From -1 to 1 by two actions, as left and right.</summary>
    [ScriptApi, Pure, GraphNode("Axis of actions (by name)", "Input", Icon = "expandWidth", Words = "axis action direction walk input", IsCommon = true)]
    public float Axis([GraphNode("Negative direction")] ReadOnlySpan<char> negative, [GraphNode("Positive direction")] ReadOnlySpan<char> positive) => InputAction.Axis(Named(negative), Named(positive));

    /// <summary>A direction by four actions, no longer than 1.</summary>
    [ScriptApi, Pure, GraphNode("Direction of actions (by name)", "Input", Icon = "directions", Words = "vector stick wasd arrows walk input")]
    public Vector2 Vector(ReadOnlySpan<char> left, ReadOnlySpan<char> right, ReadOnlySpan<char> up, ReadOnlySpan<char> down) =>
        InputAction.Vector(Named(left), Named(right), Named(up), Named(down));

    /// <summary>The action <paramref name="handle"/> names; throws for one taken out, or none.</summary>
    public InputAction Held(ulong handle) =>
        handle - 1 < (ulong)_held.Count && _held[(int)(handle - 1)] is { } action ? action
        : throw new InvalidOperationException(handle == 0 ? "no input action is given" : "the input action was taken out");

    public InputAction this[string name] => Find(name) ?? throw NoneCalled(name);

    /// <summary>The built-in actions and a project's over them: what a game starts with. Every action held before
    /// is taken out.</summary>
    public void Reset(IEnumerable<InputActionDefinition> project)
    {
        foreach (var action in _actions) Forget(action);
        _actions.Clear();
        _byName.Clear();
        BindingsChanged();
        foreach (var definition in Builtin) Set(definition);
        foreach (var definition in project)
            if (definition.Name.Length != 0) Set(definition);
    }

    /// <summary>A new action; throws for a name there already.</summary>
    public InputAction Add(InputActionDefinition definition)
    {
        if (_byName.ContainsKey(definition.Name)) throw new ArgumentException($"an input action is called \"{definition.Name}\" already");
        return Set(definition);
    }

    /// <summary>An action, new or in the place of the one of that name: its dead zone and its inputs, its state as
    /// it was.</summary>
    public InputAction Set(InputActionDefinition definition)
    {
        ArgumentException.ThrowIfNullOrEmpty(definition.Name);
        if (!_byName.TryGetValue(definition.Name, out var action))
        {
            action = new InputAction(_input, this, definition.Name);
            _held.Add(action);
            action.Handle = (ulong)_held.Count;
            _actions.Add(action);
            _byName.Add(definition.Name, action);
        }
        action.Define(definition);
        return action;
    }

    /// <summary>Takes an action out; says whether it was there.</summary>
    public bool Remove(string name)
    {
        if (!_byName.Remove(name, out var action)) return false;
        _actions.Remove(action);
        Forget(action);
        BindingsChanged();
        return true;
    }

    /// <summary>An action out of its set: its handle names nothing from now on.</summary>
    private void Forget(InputAction action)
    {
        _held[(int)action.Handle - 1] = null;
        action.Detach();
    }

    public void Rename(InputAction action, string newName)
    {
        ArgumentException.ThrowIfNullOrEmpty(newName);
        if (!action.Alive || Find(action.Name) != action) throw new ArgumentException($"\"{action.Name}\" is not one of these actions");
        if (action.Name == newName) return;
        if (_byName.ContainsKey(newName)) throw new ArgumentException($"an input action is called \"{newName}\" already");
        var oldName = action.Name;
        _byName.Remove(action.Name);
        action.Name = newName;
        Player.Renamed(oldName, newName);
        _byName.Add(newName, action);
    }

    /// <summary>Every action as a file of its own, <c>{ "fluxion_input_map": 1, "actions": [...] }</c>, with what is
    /// as it would be left out.</summary>
    public string Write()
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber(VersionField, FileVersion);
            writer.WriteStartArray("actions");
            foreach (var action in _actions) WriteAction(writer, action.Name, action.BindingList, action.Deadzone);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    internal static void WriteAction(Utf8JsonWriter writer, string name, IReadOnlyList<InputBinding> bindings, float deadzone)
    {
        writer.WriteStartObject();
        writer.WriteString("name", name);
        if (deadzone != InputAction.DefaultDeadzone) writer.WriteNumber("deadzone", deadzone);
        writer.WriteStartArray("bindings");
        foreach (var binding in bindings) WriteBinding(writer, binding);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    internal static void WriteBinding(Utf8JsonWriter writer, in InputBinding binding)
    {
        writer.WriteStartObject();
        switch (binding.Kind)
        {
            case InputBindingKind.Key:
                writer.WriteString("type", "key");
                writer.WriteString("key", EnumNames<Key>.Name(binding.Key));
                if (!binding.Physical) writer.WriteBoolean("physical", false);
                break;
            case InputBindingKind.MouseButton:
                writer.WriteString("type", "mouse_button");
                writer.WriteString("button", EnumNames<MouseButton>.Name(binding.MouseButton));
                break;
            case InputBindingKind.PadButton:
                writer.WriteString("type", "pad_button");
                writer.WriteString("button", EnumNames<GamepadButton>.Name(binding.PadButton));
                break;
            case InputBindingKind.PadAxis:
                writer.WriteString("type", "pad_axis");
                writer.WriteString("axis", EnumNames<GamepadAxis>.Name(binding.PadAxis));
                if (binding.Direction == AxisDirection.Negative) writer.WriteString("direction", "negative");
                break;
        }
        if (binding.Pad == InputBinding.HeadsetPad) writer.WriteString("pad", HeadsetPadName);
        else if (binding.Pad != InputBinding.AnyPad) writer.WriteNumber("pad", binding.Pad);
        writer.WriteEndObject();
    }

    /// <summary>Takes what a file <see cref="Write"/> wrote says of each action this game has. An action the game no
    /// longer has is passed over, so a save from before an update still reads. Says how many were taken.</summary>
    public int Read(string text)
    {
        using var document = JsonDocument.Parse(text, HandWrittenJson.Document);
        var root = document.RootElement;
        var version = root.TryGetProperty(VersionField, out var versionElement) ? versionElement.GetInt32() : FileVersion;
        if (version != FileVersion) throw new FormatException($"this input map is version {version}, and this build reads version {FileVersion}");
        if (!root.TryGetProperty("actions", out var actions)) return 0;
        var taken = 0;
        foreach (var element in actions.EnumerateArray())
        {
            if (!_byName.ContainsKey(Text(element, "name"))) continue;
            Set(ReadAction(element));
            taken++;
        }
        return taken;
    }

    internal static InputActionDefinition ReadAction(JsonElement element)
    {
        var deadzone = element.TryGetProperty("deadzone", out var deadzoneElement) ? deadzoneElement.GetSingle() : InputAction.DefaultDeadzone;
        InputBinding[] bindings = element.TryGetProperty("bindings", out var bindingElements) ? [.. bindingElements.EnumerateArray().Select(ReadBinding)] : [];
        return new InputActionDefinition(Text(element, "name"), bindings, deadzone);
    }

    internal static InputBinding ReadBinding(JsonElement element)
    {
        var pad = !element.TryGetProperty("pad", out var padElement) ? InputBinding.AnyPad
            : padElement.ValueKind != JsonValueKind.String ? padElement.GetInt32()
            : padElement.ValueEquals(HeadsetPadName) ? InputBinding.HeadsetPad
            : throw new FormatException($"no controller is called '{padElement.GetString()}'");
        var type = element.GetProperty("type").GetString();
        return type switch
        {
            "key" => InputBinding.OfKey(EnumNames<Key>.Parse(Text(element, "key")),
                                        !element.TryGetProperty("physical", out var physical) || physical.GetBoolean()),
            "mouse_button" => InputBinding.OfMouseButton(EnumNames<MouseButton>.Parse(Text(element, "button"))),
            "pad_button" => InputBinding.OfPadButton(EnumNames<GamepadButton>.Parse(Text(element, "button")), pad),
            "pad_axis" => InputBinding.OfPadAxis(EnumNames<GamepadAxis>.Parse(Text(element, "axis")),
                                                 element.TryGetProperty("direction", out var direction) && direction.GetString() == "negative"
                                                     ? AxisDirection.Negative : AxisDirection.Positive, pad),
            _ => throw new FormatException($"no input binding is of type \"{type}\""),
        };
    }

    private static string Text(JsonElement element, string field) => element.GetProperty(field).GetString() ?? "";
}
