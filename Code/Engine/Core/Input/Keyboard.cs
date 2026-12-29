// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using System.Runtime.CompilerServices;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Platform;

namespace Fluxion.Core.Input;

/// <summary>Something typed this frame, in order: a character meant, or a key that may mean an edit (an arrow, a
/// backspace, a repeat of one).</summary>
public readonly struct TypedInput
{
    internal TypedInput(uint character, in KeyData key)
    {
        Character = character;
        Key = key;
    }

    /// <summary>The codepoint, or nought for a key.</summary>
    public uint Character { get; }
    public KeyData Key { get; }
    public bool IsCharacter => Character != 0;
}

/// <summary>The keyboard this frame: which keys are down, which went down or up by the input's
/// <see cref="InputManager.Clock"/>, and what was typed.
/// <code>
/// if (Input.Keyboard.JustPressed(Key.Space)) Jump();
/// </code></summary>
[ScriptApi, GraphNode("", "Input", Icon = "keyboard")]
public sealed class Keyboard : IScriptCurrent<Keyboard>
{
    static Keyboard IScriptCurrent<Keyboard>.Current => ApiCall.Current<GameWorld>().Input.Keyboard;

    /// <summary>Typed characters and key events kept a frame; more are dropped rather than grown.</summary>
    public const int TypedCapacity = 32;

    private readonly InputManager _input;
    private KeyBits _down, _pressed, _released, _fixedPressed, _fixedReleased;
    /// <summary>The same keys by what the layout calls them: what an action bound to a key that is not physical
    /// reads.</summary>
    private KeyBits _virtualDown, _virtualPressed;
    private readonly TypedInput[] _typed = new TypedInput[TypedCapacity];
    private readonly KeyData[] _events = new KeyData[TypedCapacity];
    private int _typedCount, _eventCount;

    internal Keyboard(InputManager input) => _input = input;

    /// <summary>What was held down when the last event came, from the keyboard or the mouse.</summary>
    [GraphNode("Shift, Ctrl and Alt that are held", Words = "modifiers")]
    public Mods Mods { get; internal set; }

    /// <summary>Everything typed this frame, in order.</summary>
    public ReadOnlySpan<TypedInput> Typed => _typed.AsSpan(0, _typedCount);

    /// <summary>Every key that went down, came up or repeated this frame, in order.</summary>
    public ReadOnlySpan<KeyData> Events => _events.AsSpan(0, _eventCount);

    [GraphNode("Is any key held down", Words = "press anything")]
    public bool AnyDown => !_down.IsEmpty;

    [Pure, GraphNode("Is a key held down", Words = "pressed hold", IsCommon = true)]
    public bool IsDown(Key key) => KeyBits.TryIndex(key, out var index) && _down.Contains(index);

    /// <summary>Whether it went down this frame, or since the last fixed step in a fixed system.</summary>
    [Pure, GraphNode("Was a key just pressed", Words = "hit down", IsCommon = true)]
    public bool JustPressed(Key key) =>
        KeyBits.TryIndex(key, out var index) && (_input.Clock == InputClock.Fixed ? _fixedPressed : _pressed).Contains(index);

    [Pure, GraphNode("Was a key just let go", Words = "released up")]
    public bool JustReleased(Key key) =>
        KeyBits.TryIndex(key, out var index) && (_input.Clock == InputClock.Fixed ? _fixedReleased : _released).Contains(index);

    /// <summary>-1, 0 or 1 from two keys held.</summary>
    [Pure, GraphNode("One key or the other", Words = "axis left right")]
    public float Axis(Key negative, Key positive) => (IsDown(positive) ? 1 : 0) - (IsDown(negative) ? 1 : 0);

    /// <summary>How far down a key binding is, nought or one; <paramref name="tapped"/> is set when it went down this
    /// frame.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal float Read(in CompiledBinding binding, ref bool tapped)
    {
        if (binding.Physical)
        {
            tapped |= _pressed.Contains(binding.Source);
            return _down.Contains(binding.Source) ? 1 : 0;
        }
        tapped |= _virtualPressed.Contains(binding.Source);
        return _virtualDown.Contains(binding.Source) ? 1 : 0;
    }

    internal void Apply(in KeyData key)
    {
        Mods = key.Mods;
        _input.RecordKey(key);
        if (key.Action != KeyAction.Repeat)
        {
            _input.ActionsChanged();
            _input.EdgesAdded();
        }
        // A repeat sets no edge: it is a press to a menu, not to a jump button, and reaches text through Typed.
        if (KeyBits.TryIndex(key.Key, out var index))
        {
            if (key.Action == KeyAction.Press)
            {
                _down.Add(index);
                _pressed.Add(index);
                _fixedPressed.Add(index);
                _input.LastDevice = InputDevice.Keyboard;
            }
            else if (key.Action == KeyAction.Release)
            {
                _down.Remove(index);
                _released.Add(index);
                _fixedReleased.Add(index);
            }
        }
        if (KeyBits.TryIndex(key.VirtualKey, out var virtualIndex))
        {
            if (key.Action == KeyAction.Press)
            {
                _virtualDown.Add(virtualIndex);
                _virtualPressed.Add(virtualIndex);
            }
            else if (key.Action == KeyAction.Release)
            {
                _virtualDown.Remove(virtualIndex);
            }
        }
        if (key.Action != KeyAction.Release) PushTyped(new TypedInput(0, key));
        if (_eventCount < TypedCapacity) _events[_eventCount++] = key;
    }

    /// <summary>A character typed.</summary>
    internal void Type(uint codepoint, Mods mods)
    {
        Mods = mods;
        PushTyped(new TypedInput(codepoint, default));
    }

    internal void BeginFrame()
    {
        _typedCount = 0;
        _eventCount = 0;
    }

    internal void ForgetFrameEdges()
    {
        _pressed = default;
        _released = default;
        _virtualPressed = default;
    }

    internal void ForgetFixedEdges()
    {
        _fixedPressed = default;
        _fixedReleased = default;
    }

    /// <summary>Every key held lets go, with its edge.</summary>
    internal void ReleaseAll()
    {
        _released.UnionWith(_down);
        _fixedReleased.UnionWith(_down);
        _down = default;
        _virtualDown = default;
    }

    private void PushTyped(in TypedInput typed)
    {
        // Dropped rather than grown, so nothing allocates inside the event loop.
        if (_typedCount < TypedCapacity) _typed[_typedCount++] = typed;
    }
}
