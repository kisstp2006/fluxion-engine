// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Live;

/// <summary>The camera that a person flies about the running game with, steered by the keys of the editor's own view, and what they click on in the game's
/// picture. Nothing of the game notices: only its picture is seen from elsewhere, and the mouse and the keys are not the game's meanwhile. Controllers are: one
/// can so be looked at who plays.</summary>
internal sealed partial class FreeCamera(LiveTalk talk, GameApplication application)
{
    /// <summary>So far the pointer may go while it is pressed and still make a click, at 96 dots an inch.</summary>
    private const float ClickReach = 4;
    /// <summary>Of what lies behind each other at a place no more is told than so many.</summary>
    private const int MostSeen = 64;
    private const Mods Held = Mods.Shift | Mods.Control | Mods.Alt | Mods.Super;

    private enum Act { None, Fly, Slide, TurnAbout }

    [Flags]
    private enum Ways { None = 0, Forward = 1, Back = 2, Right = 4, Left = 8, Up = 16, Down = 32 }

    private readonly record struct Press(MouseButton Button, Act Does, Vector2 From, Mods Mods, bool IsDrag = false);

    private static readonly Dictionary<string, Act> Acts = new() { ["fly"] = Act.Fly, ["slide"] = Act.Slide, ["turn-about"] = Act.TurnAbout };
    private static readonly Dictionary<string, Ways> Directions = new()
    {
        ["fly-forward"] = Ways.Forward, ["fly-back"] = Ways.Back, ["fly-right"] = Ways.Right, ["fly-left"] = Ways.Left, ["fly-up"] = Ways.Up, ["fly-down"] = Ways.Down,
    };
    private static readonly Dictionary<string, MouseButton> Drags = new() { ["LeftDrag"] = MouseButton.Left, ["MiddleDrag"] = MouseButton.Middle, ["RightDrag"] = MouseButton.Right };

    // What the person's keys do.
    private readonly Dictionary<(MouseButton Button, Mods Held), Act> _acts = [];
    private readonly Dictionary<Key, Ways> _directions = [];
    private readonly HashSet<(Key Key, Mods Held)> _switches = [];
    private readonly HashSet<Mods> _picksPart = [];
    private string? _title, _titleBefore;

    private Viewpoint3D? _spaceView;
    private Viewpoint2D? _flatView;
    private FreeView3D _space;
    private FreeView2D _flat;
    private float _fieldOfView;
    /// <summary>The world is seen in 3D; one whose scene is still being read becomes so when its camera is there.</summary>
    private bool _hasSpace;
    /// <summary>What is steered is the 2D world, though there is a 3D one behind it: what was picked last is flat.</summary>
    private bool _prefersFlat;
    private bool _isSteered, _isFlatSteered;

    private Press? _press;
    private Vector2 _pointer, _clicked = new(float.NegativeInfinity);
    private Mods _mods;
    private Ways _flying;
    private double _speed = FlightSpeed.First;
    private long _flownAt;
    /// <summary>Something that needs to know what is at a place, once all is there to say so.</summary>
    private (Task Ready, Action Then)? _awaited;
    private readonly List<SeenThing> _seen = [];

    /// <summary>There is a picture of a world to fly about in, which is not that of a headset.</summary>
    private bool _canFly;
    public bool IsFree { get; private set; }
    /// <summary>What the picture is seen by, as the wire has it.</summary>
    public string? Kind => IsFree ? LiveWire.FreeCamera : _canFly ? LiveWire.OwnCamera : null;

    /// <summary>What a hand steers is flat, now or as soon as it may.</summary>
    public bool IsFlat => _prefersFlat || !(IsFree ? _hasSpace : _spaceView?.Sight?.Invoke() is not null);
    private Vector2 Size => application.Graphics is { } graphics ? new(graphics.Width, graphics.Height) : Vector2.One;
    private float Reach => ClickReach * (application.Window?.ContentScale.X ?? 1);

    /// <summary>Takes the keys of the person's own set.</summary>
    public void Learn(JsonElement message)
    {
        _acts.Clear();
        _directions.Clear();
        _switches.Clear();
        _picksPart.Clear();
        foreach (var each in message.ListOf("keys"))
        {
            var (does, named, held) = (each.TextOf("does") ?? "", each.TextOf("key") ?? "", (Mods)each.WholeOf("held"));
            var isKey = Enum.TryParse<Key>(named, out var key);
            if (does == "free" && isKey) _switches.Add((key, held));
            else if (does == "pick-part") _picksPart.Add(held);
            else if (isKey && Directions.TryGetValue(does, out var way)) _directions[key] = way;
            else if (Acts.TryGetValue(does, out var act) && Drags.TryGetValue(named, out var button)) _acts[(button, held)] = act;
        }
        _title = message.TextOf("title");
        application.ToolInput = Hear;
    }

    /// <summary>Goes over to the world that runs now, in which a free camera begins where the game's own stands.</summary>
    public void Follow(GameWorld? world)
    {
        LeaveViews();
        (_spaceView, _flatView) = (world?.ModuleOrAdd<Viewpoint3D>(), world?.ModuleOrAdd<Viewpoint2D>());
        (_awaited, _clicked) = (null, new(float.NegativeInfinity));
        Look();
        if (IsFree) Begin();
    }

    /// <summary>Looks whether there is a picture to fly about in, which a headset may come to have.</summary>
    public void Look()
    {
        _canFly = application.Graphics is { PacedElsewhere: false } && (_spaceView?.Things ?? _flatView?.Things) is not null;
        // Between two worlds there is none, and the next is flown about in again.
        if (!_canFly && _spaceView is not null) Set(false);
    }

    // ---- Whose the picture is

    public void Set(bool on)
    {
        if (on == IsFree || on && !_canFly) return;
        (IsFree, application.IsInputLent) = (on, on);
        LetGo();
        if (on) Begin();
        else LeaveViews();
        SayInTitle();
        application.DrawAgain();
    }

    /// <summary>The editor is gone.</summary>
    public void End()
    {
        Set(false);
        if (application.ToolInput == Hear) application.ToolInput = null;
    }

    private void SayInTitle()
    {
        if (application.Window is not { } window || _title is null || !OperatingSystem.IsWindows()) return;
        if (IsFree)
        {
            _titleBefore = TitleOf(window);
            window.Title = $"{_titleBefore} – {_title}";
        }
        else if (_titleBefore is { } before)
        {
            // One that the game has changed meanwhile is the game's.
            if (TitleOf(window) == $"{before} – {_title}") window.Title = before;
            _titleBefore = null;
        }
    }

    private static string TitleOf(Window window)
    {
        const int Longest = 512;
        Span<char> title = stackalloc char[Longest];
        return title[..GetWindowTextW((nint)window.NativeHandle, title, Longest)].ToString();
    }

    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetWindowTextW(nint window, Span<char> text, int length);

    private void LeaveViews()
    {
        if (_spaceView is not null) _spaceView.Tool = null;
        if (_flatView is not null) _flatView.Tool = null;
    }

    private void Begin()
    {
        (_hasSpace, _prefersFlat, _isSteered, _isFlatSteered) = (false, false, false, false);
        if (_flatView?.Shown?.Invoke() is { } shown) _flat = new(shown.Middle, shown.Zoom, shown.Rotation);
        BeginInSpace();
        Show();
    }

    private void BeginInSpace()
    {
        if (OwnLook() is not { } own) return;
        (_hasSpace, _space, _fieldOfView) = (true, own.Look, own.FieldOfView);
        if (_awaited is null && _spaceView?.Things is { } things && things.Ready(Size / 2) is { IsCompleted: false } ready) Await(ready, () =>
        {
            if (!_isSteered && OwnLook() is { } known) (_space, _) = known;
        });
    }

    /// <summary>The look of the game's own camera: a free one goes on from it, about what stands in its middle.</summary>
    private (FreeView3D Look, float FieldOfView)? OwnLook()
    {
        if (_spaceView?.Sight?.Invoke() is not { } sight || !_spaceView.TryFind(out var placed)) return null;
        var distance = FreeView3D.FirstDistance;
        if (_spaceView.Things is { } things && things.Ready(Size / 2).IsCompleted)
        {
            _seen.Clear();
            things.At(Size / 2, _seen);
            if (_seen is [var first, ..]) distance = first.Distance;
        }
        var look = FreeView3D.From(placed, distance);
        return sight.Height > 0 ? (look.ShowingHeight(sight.Height), FreeView3D.UsualFieldOfView) : (look, sight.FieldOfView);
    }

    /// <summary>Has the picture be seen from where the camera is by now.</summary>
    private void Show()
    {
        if (_hasSpace) _spaceView!.Tool = new(_space.Placed, _fieldOfView);
        // What is drawn flat over a world in 3D goes on following the game, until it is moved itself.
        if (_flatView is not null) _flatView.Tool = _isFlatSteered || !_hasSpace ? _flat.OnPixels(Size) is var flat ? new(flat.Middle, flat.Zoom, flat.Rotation) : null : null;
        application.DrawAgain();
    }

    /// <summary>Between two frames: flies on, and does what waited for something.</summary>
    public void Do()
    {
        if (_awaited is { Ready.IsCompleted: true } awaited)
        {
            _awaited = null;
            awaited.Then();
        }
        if (!IsFree) return;
        if (!_hasSpace)
        {
            BeginInSpace();
            if (_hasSpace) Show();
        }
        if (_press is not { Does: Act.Fly } || _flying == Ways.None || IsFlat)
        {
            _flownAt = 0;
            return;
        }
        var now = Stopwatch.GetTimestamp();
        var seconds = _flownAt == 0 ? 0 : Math.Min((float)Stopwatch.GetElapsedTime(_flownAt, now).TotalSeconds, FlightSpeed.LongestStep);
        _flownAt = now;
        float Way(Ways there, Ways back) => (_flying.HasFlag(there) ? 1 : 0) - (_flying.HasFlag(back) ? 1 : 0);
        var speed = _speed * (_mods.HasFlag(Mods.Shift) ? FlightSpeed.FastTimes : 1);
        _space = _space.Flown(new Vector3(Way(Ways.Right, Ways.Left), Way(Ways.Up, Ways.Down), Way(Ways.Forward, Ways.Back)) * (float)speed, seconds);
        (_isSteered, _press) = (true, _press.Value with { IsDrag = true });
        Show();
    }

    private void Await(Task ready, Action then)
    {
        _awaited = (ready, then);
        // A game that is held still takes no frame by itself.
        ready.ContinueWith(_ => application.Wake(), TaskScheduler.Default);
    }

    // ---- The mouse and the keys

    private bool Hear(in Event happened)
    {
        switch (happened.Kind)
        {
            case EventKind.Key when _switches.Contains((happened.Key.Key, happened.Key.Mods & Held)) && _canFly:
                if (happened.Key.Action == KeyAction.Press) Set(!IsFree);
                return true;
            case EventKind.Focus when !happened.State.Value:
                LetGo();
                return false;
        }
        if (!IsFree && !application.IsHeld) return false;
        switch (happened.Kind)
        {
            case EventKind.MouseButton: return TakeButton(happened.Button);
            case EventKind.Cursor: return TakeMove(application.Input.ToArea(happened.Cursor.X, happened.Cursor.Y));
            case EventKind.Scroll when IsFree:
                Turn((float)happened.Scroll.Y);
                return true;
            case EventKind.Key when IsFree:
                TakeKey(happened.Key);
                return true;
            case EventKind.Char or EventKind.Touch or EventKind.Preedit or EventKind.TextEdited or EventKind.TextDone: return IsFree;
            default: return false;
        }
    }

    private void LetGo() => (_press, _flying, _mods) = (null, Ways.None, Mods.None);

    private void TakeKey(in KeyData key)
    {
        _mods = key.Mods & Held;
        if (key.Action == KeyAction.Release) _mods &= ~ModOf(key.Key);
        else _mods |= ModOf(key.Key);
        if (!_directions.TryGetValue(key.Key, out var way)) return;
        if (key.Action == KeyAction.Release) _flying &= ~way;
        else if (_press is { Does: Act.Fly }) _flying |= way;
        application.DrawAgain();
    }

    private static Mods ModOf(Key key) => key is Key.LeftShift or Key.RightShift ? Mods.Shift : Mods.None;

    private bool TakeButton(in ButtonData button)
    {
        _pointer = application.Input.ToArea(button.X, button.Y);
        _mods = button.Mods & Held;
        if (button.Action == KeyAction.Press)
        {
            // While the game only stands still it can be clicked in, and nothing else is taken from it.
            if (_press is not null || !IsFree && button.Button != MouseButton.Left) return IsFree;
            _press = new(button.Button, IsFree ? _acts.GetValueOrDefault((button.Button, _mods)) : Act.None, _pointer, _mods);
            (_flying, _flownAt) = (Ways.None, 0);
            return true;
        }
        if (_press is not { } press || press.Button != button.Button) return IsFree;
        LetGo();
        if (press is { Button: MouseButton.Left, IsDrag: false }) Click(_pointer, press.Mods);
        return true;
    }

    private bool TakeMove(Vector2 pointer)
    {
        var by = pointer - _pointer;
        _pointer = pointer;
        if (_press is not { } press) return IsFree;
        if (Vector2.Distance(pointer, press.From) > Reach) _press = press with { IsDrag = true };
        if (!IsFree || press.Does == Act.None || by == Vector2.Zero) return true;
        if (IsFlat) (_flat, _isFlatSteered) = (_flat.Slid(by), true);
        else
            (_space, _isSteered) = (press.Does switch
            {
                Act.Fly => _space.Turned(by),
                Act.TurnAbout => _space.TurnedAbout(by),
                _ => _space.Slid(by, _space.PixelAtPivot(_fieldOfView, Size.Y)),
            }, true);
        Show();
        return true;
    }

    private void Turn(float notches)
    {
        if (_press is { Does: Act.Fly } && !IsFlat)
        {
            _speed = FlightSpeed.After(_speed, notches);
            return;
        }
        if (IsFlat) (_flat, _isFlatSteered) = (_flat.Nearer(notches, _pointer, Size), true);
        else (_space, _isSteered) = (_space.Nearer(notches, _space.Toward(_pointer, Size, _fieldOfView)), true);
        Show();
    }

    // ---- What is clicked on

    private void Click(Vector2 at, Mods held)
    {
        var isAgain = Vector2.Distance(at, _clicked) <= Reach;
        _clicked = at;
        if ((_flatView?.Things ?? _spaceView?.Things) is null) return;
        var ready = Task.WhenAll(_flatView?.Things?.Ready(at) ?? Task.CompletedTask, _spaceView?.Things?.Ready(at) ?? Task.CompletedTask);
        if (ready.IsCompleted) Tell();
        else Await(ready, Tell);

        void Tell()
        {
            _seen.Clear();
            // What is flat is drawn over the world in 3D.
            _flatView?.Things?.At(at, _seen);
            _prefersFlat = _seen.Count > 0;
            _spaceView?.Things?.At(at, _seen);
            talk.Send(LiveWire.Clicked, json =>
            {
                json.WriteNumber("world", application.State?.WorldIfActive?.Number ?? 0);
                json.WriteStartArray("things");
                foreach (var id in _seen.Select(seen => seen.Thing.Id.Value).Distinct().Take(MostSeen)) json.WriteNumberValue(id);
                json.WriteEndArray();
                json.WriteBoolean("adds", held.HasFlag(Mods.Control));
                json.WriteBoolean("part", _picksPart.Contains(held));
                json.WriteBoolean("again", isAgain);
            });
        }
    }

    /// <summary>Answers from where the picture is seen.</summary>
    public void TellEye(JsonElement message) => talk.Send(LiveWire.Seen, json =>
    {
        json.WriteNumber("n", message.WholeOf("n"));
        if (!_canFly) return;
        var isFlat = IsFlat;
        if (isFlat)
        {
            var shown = _flatView?.Shown?.Invoke() ?? new(Vector2.Zero);
            var flat = IsFree ? _flat : new(shown.Middle, shown.Zoom, shown.Rotation);
            Write(new(flat.Middle, 0), Quaternion.Identity, flat.Rotation, 0, Size.Y / flat.Zoom);
        }
        else if ((IsFree ? (_space, _fieldOfView) : OwnLook()) is var (look, fieldOfView)) Write(look.Placed.Position, look.Placed.Rotation, 0, look.Distance, look.PixelAtPivot(fieldOfView, 1));

        void Write(Vector3 place, Quaternion turn, float angle, float distance, float height)
        {
            json.WriteBoolean("flat", isFlat);
            WriteAll("place", [place.X, place.Y, place.Z]);
            WriteAll("turn", [turn.X, turn.Y, turn.Z, turn.W]);
            json.WriteNumber("angle", angle);
            json.WriteNumber("distance", distance);
            json.WriteNumber("height", height);
        }

        void WriteAll(string member, ReadOnlySpan<float> numbers)
        {
            json.WriteStartArray(member);
            foreach (var number in numbers) json.WriteNumberValue(number);
            json.WriteEndArray();
        }
    });
}
