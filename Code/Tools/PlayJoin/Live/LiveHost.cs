// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.World;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Live;

/// <summary>The game's end of the talk with the editor that plays it. What the editor asks for is done between two frames, on the game's thread, and
/// what it looks at is looked at a few times a second, so that a game nobody looks into spends nothing on it but a glance at an empty queue.</summary>
internal sealed class LiveHost : IDisposable
{
    /// <summary>What a frame may spend on looking; the rest waits for the next ones.</summary>
    private static readonly TimeSpan FrameShare = TimeSpan.FromMilliseconds(0.2);
    /// <summary>What it may spend while somebody waits for something new, as for the first that is found of a name.</summary>
    private static readonly TimeSpan AwaitedShare = TimeSpan.FromMilliseconds(1);
    /// <summary>One that is held still has all the time there is, and few frames.</summary>
    private static readonly TimeSpan HeldShare = TimeSpan.FromMilliseconds(8);
    /// <summary>How long the editor, which waits for it, has to take the call.</summary>
    private const int ConnectMilliseconds = 5000;
    /// <summary>How long a game that starts unseen waits with its first frame for the editor's pictures.</summary>
    private static readonly TimeSpan PicturesTime = TimeSpan.FromSeconds(3);

    private readonly GameApplication _application;
    private readonly NamedPipeClientStream _pipe;
    private readonly LiveTalk _talk;
    private readonly ConcurrentQueue<(string Kind, JsonElement Message)> _heard = new();
    /// <summary>What was heard while the game stood still in the middle of a frame, and changes it: for the next one.</summary>
    private readonly Queue<(string Kind, JsonElement Message)> _heardMidFrame = new();
    private readonly LiveTree _tree;
    private readonly LiveThings _things;
    private readonly CodeTaker _code;
    private readonly FileTaker _files;
    private readonly PictureTaker _pictures;
    private readonly FreeCamera _camera;
    private readonly PickedFrame _frame;
    private readonly LiveFigureCounter _figures;
    /// <summary>Something was heard or the editor left.</summary>
    private readonly AutoResetEvent _isTold = new(false);
    private readonly LiveLook[] _looks;
    private volatile bool _isJoined, _isLeft;
    private GameWorld? _world;
    private Told? _told;
    private int _turn;
    private bool _awaitsPictures;

    private LiveHost(GameApplication application, string pipe, bool isShownThere)
    {
        (_application, _awaitsPictures) = (application, isShownThere);
        _pipe = new(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        _talk = new(_pipe, Hear, Left, what => Log.Warning($"Connection to the editor: {what}."));
        (_tree, _things, _figures, _code, _files, _pictures) = (new(_talk), new(_talk, application), new(_talk, application), new(_talk, application), new(_talk, application), new(_talk, application));
        (_camera, _frame) = (new(_talk, application), new(application, _things));
        _looks = [_tree.Lists, _things.Fields, _tree.Search];
        application.FrameStarting += Do;
        application.FrameDrawn += Look;
        application.StandingStill += DoMidFrame;
    }

    /// <summary>Has the game be looked into by the editor that listens at a pipe. It comes in beside the game, which begins at once.</summary>
    /// <param name="isShownThere">The game started unseen, as the editor is to give it pictures to draw into.</param>
    public static LiveHost Join(GameApplication application, string pipe, bool isShownThere = false)
    {
        var host = new LiveHost(application, pipe, isShownThere);
        new Thread(host.Connect) { IsBackground = true, Name = "joins the editor" }.Start();
        return host;
    }

    private void Connect()
    {
        try
        {
            _pipe.Connect(ConnectMilliseconds);
        }
        catch (Exception failure) when (failure is IOException or TimeoutException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException)
        {
            if (!_isLeft) Log.Warning($"The editor could not connect to the game: {failure.Message}");
            Left();
            return;
        }
        _talk.Begin("talk with the editor");
        _isJoined = true;
        Wake();
    }

    private void Hear(string kind, JsonElement message)
    {
        _heard.Enqueue((kind, message));
        Wake();
    }

    private void Left()
    {
        _isLeft = true;
        Wake();
    }

    private void Wake()
    {
        _isTold.Set();
        _application.Wake();
    }

    // ---- Between two frames

    private bool _hasGreeted;

    /// <summary>Does what the editor asked for since the last frame.</summary>
    private void Do()
    {
        if (_awaitsPictures) AwaitPictures();
        _figures.FrameBegan = Stopwatch.GetTimestamp();
        if (_isLeft)
        {
            LetGo();
            return;
        }
        if (_faults?.Take() == true) _application.IsHeld = true;
        if (!_isJoined) return;
        HearAll();
        _pictures.Do();
        _camera.Do();
        _frame.Show(_things.HasPicked && (_camera.IsFree || _application.IsHeld));
        if (_code.Swap())
        {
            _tree.Forget();
            _things.Forget();
            _application.DrawAgain();
        }
        if (!_files.IsAtWork) return;
        _files.Tell();
        _application.DrawAgain();
    }

    /// <summary>A game that nobody has seen yet begins once it is known where it is shown: in the editor's pictures, or else in its own window.</summary>
    private void AwaitPictures()
    {
        _awaitsPictures = false;
        for (var began = Stopwatch.GetTimestamp(); !_isLeft && _application.ShownElsewhere is not null && !_pictures.IsTaken; _isTold.WaitOne(PicturesTime / 10))
        {
            if (_isJoined) HearAll();
            if (Stopwatch.GetElapsedTime(began) < PicturesTime) continue;
            Log.Warning("The editor cannot display the game because the game has its own window.");
            break;
        }
        if (!_pictures.IsTaken) _application.ShowItself();
    }

    private void HearAll()
    {
        if (!_hasGreeted) Greet();
        while (_heardMidFrame.TryDequeue(out var heard) || _heard.TryDequeue(out heard))
        {
            Attempt(heard.Kind, heard.Message);
            // It may have changed what is seen, also in a game that is held still.
            _application.DrawAgain();
        }
    }

    private void Attempt(string kind, JsonElement message)
    {
        try
        {
            Do(kind, message);
        }
        catch (Exception fault)
        {
            Log.Error($"The editor command '{kind}' failed: {fault}");
        }
    }

    /// <summary>The game stands still in the middle of a frame, as at a stop of a graph: it is looked into as ever and told what lets it go on, and what would
    /// change it waits until it does.</summary>
    private void DoMidFrame()
    {
        if (_isLeft)
        {
            // Who holds it there sees by this that nobody can let it go on any more. The rest is done before the next frame.
            Core.Diagnostics.Live.SendBy(null);
            return;
        }
        if (!_isJoined) return;
        if (!_hasGreeted) Greet();
        while (_heard.TryDequeue(out var heard))
            if (heard.Kind is LiveWire.Watch or LiveWire.Open or LiveWire.Find or LiveWire.Where or LiveWire.Pick or LiveWire.Eye || Core.Diagnostics.Live.IsHeardMidFrame(heard.Kind))
                Attempt(heard.Kind, heard.Message);
            else _heardMidFrame.Enqueue(heard);
        TellState();
        LookAround();
    }

    /// <summary>Hears that something went wrong, whichever thread says it.</summary>
    private sealed class Faults(Action heard) : LogWriter
    {
        private volatile bool _isHeard;

        public override void Write(in LogEntry entry)
        {
            if (entry.Level != LogLevel.Error) return;
            _isHeard = true;
            heard();
        }

        /// <summary>Whether one was heard since this was asked last.</summary>
        public bool Take() => _isHeard && !(_isHeard = false);
    }

    private Faults? _faults;

    /// <summary>The frame that a fault came in is gone through to its end, and no other is begun.</summary>
    private void HoldAtFaults(bool on)
    {
        if (on == _faults is not null) return;
        if (_faults is { } heard) Log.RemoveWriter(heard);
        _faults = on ? new(_application.Wake) : null;
        if (_faults is { } hears) Log.AddWriter(hears);
    }

    private void Greet()
    {
        _hasGreeted = true;
        Core.Diagnostics.Live.SendBy(_talk.Send);
        _talk.Send(LiveWire.Live, json =>
        {
            json.WriteNumber("version", LiveWire.Version);
            json.WriteNumber("process", Environment.ProcessId);
            json.WriteBoolean("debugger", Debugger.IsAttached);
            if (_application.Graphics is { } graphics)
            {
                json.WriteString("backend", graphics.Device.Backend.ToString());
                if (graphics.Device.Native is { } native) json.WriteNumber("card", native.AdapterLuid);
            }
            json.WriteStartArray("can");
            foreach (var can in (ReadOnlySpan<string>)["tree", "fields", "figures", "faults", LiveWire.Files]) json.WriteStringValue(can);
            if (CodeTaker.CanTake) json.WriteStringValue(LiveWire.Code);
            if (PictureTaker.CanTake(_application)) json.WriteStringValue(LiveWire.Pictures);
            if (_application.Graphics is not null) json.WriteStringValue("camera");
            json.WriteEndArray();
        });
    }

    private void Do(string kind, JsonElement message)
    {
        switch (kind)
        {
            case LiveWire.Watch: _figures.IsOn = message.IsSet("figures"); return;
            case LiveWire.Faults: HoldAtFaults(message.IsSet("on")); return;
            case LiveWire.Open: _tree.Open(message); return;
            case LiveWire.Find: _tree.Find(message); return;
            case LiveWire.Where: _tree.TellWay(message); return;
            case LiveWire.Pick: _things.Pick(message); return;
            case LiveWire.Set: _things.Set(message); return;
            case LiveWire.Code: _code.Take(message); return;
            case LiveWire.Files: _files.Take(message); return;
            case LiveWire.Pictures: _pictures.Take(message); return;
            case LiveWire.Window: _pictures.ShowItself(); return;
            case LiveWire.Drop: _pictures.Drop(message); return;
            case LiveWire.Steer:
                _camera.Learn(message);
                _frame.Accent = (uint)message.WholeOf("accent");
                return;
            case LiveWire.Free: _camera.Set(message.IsSet("on")); return;
            case LiveWire.Eye: _camera.TellEye(message); return;
            default: Core.Diagnostics.Live.Tell(kind, message); return;
        }
    }

    // ---- After a frame

    /// <summary>Looks at what the editor shows, a little in each frame.</summary>
    private void Look()
    {
        if (!_hasGreeted || _isLeft) return;
        TellState();
        _pictures.Look();
        _figures.Count();
        LookAround();
    }

    private void LookAround()
    {
        // An editor that does not read is told no more for now: it would only be old when it is read.
        if (_talk.IsBehind) return;
        var (began, share) = (Stopwatch.GetTimestamp(), _application.IsHeld ? HeldShare : FrameShare);
        foreach (var look in _looks)
            if (look.IsAwaited && share < AwaitedShare) share = AwaitedShare;
        // Each in its turn, so that a long one leaves time for the others.
        for (var idle = 0; idle < _looks.Length && Stopwatch.GetElapsedTime(began) < share; _turn = (_turn + 1) % _looks.Length) idle = _looks[_turn].Step() ? 0 : idle + 1;
    }

    private sealed record Told(int World, string[] Scenes, bool IsHeld, bool IsPaused, float Speed, bool IsPointerLocked, bool HasDebugger, string? Camera, bool IsFlat);

    /// <summary>Tells how the game stands, where that is otherwise than it was told.</summary>
    private void TellState()
    {
        var world = _application.State?.WorldIfActive;
        if (world != _world)
        {
            _world = world;
            _tree.Follow(world);
            _things.Follow(world);
            _camera.Follow(world);
        }
        _camera.Look();
        var isPaused = world?.Paused == true;
        var scenes = _application.State?.LoadedScenes ?? [];
        if (_told is { } told && told.World == (world?.Number ?? 0) && told.IsHeld == _application.IsHeld && told.IsPaused == isPaused && told.Speed == _application.ToolSpeed
            && told.IsPointerLocked == _application.Input.Mouse.Locked && told.HasDebugger == Debugger.IsAttached && told.Camera == _camera.Kind && told.IsFlat == _camera.IsFlat && told.Scenes.Length == scenes.Count) return;
        Tell(new(world?.Number ?? 0, [.. scenes], _application.IsHeld, isPaused, _application.ToolSpeed, _application.Input.Mouse.Locked, Debugger.IsAttached, _camera.Kind, _camera.IsFlat));
    }

    private void Tell(Told state)
    {
        _told = state;
        _talk.Send(LiveWire.State, json =>
        {
            json.WriteNumber("world", state.World);
            json.WriteStartArray("scenes");
            foreach (var scene in state.Scenes) json.WriteStringValue(scene);
            json.WriteEndArray();
            json.WriteBoolean("held", state.IsHeld);
            json.WriteBoolean("paused", state.IsPaused);
            json.WriteNumber("speed", state.Speed);
            json.WriteBoolean("locked", state.IsPointerLocked);
            json.WriteBoolean("debugger", state.HasDebugger);
            if (state.Camera is { } camera) json.WriteString("camera", camera);
            if (state.IsFlat) json.WriteBoolean("flat", true);
        });
    }

    /// <summary>The editor is gone: the game runs on as it would by itself.</summary>
    private void LetGo()
    {
        _application.FrameStarting -= Do;
        _application.FrameDrawn -= Look;
        _application.StandingStill -= DoMidFrame;
        Core.Diagnostics.Live.SendBy(null);
        HoldAtFaults(false);
        _pictures.ShowItself();
        _camera.End();
        _frame.Dispose();
        if (!_hasGreeted) return;
        (_application.IsHeld, _application.ToolSpeed) = (false, 1);
    }

    /// <summary>Ends the talk; the editor hears that the game left.</summary>
    public void Dispose()
    {
        _isLeft = true;
        _talk.Dispose();
        _pictures.Dispose();
    }
}
