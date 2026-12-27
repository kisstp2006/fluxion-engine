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

    private readonly GameApplication _application;
    private readonly NamedPipeClientStream _pipe;
    private readonly LiveTalk _talk;
    private readonly ConcurrentQueue<(string Kind, JsonElement Message)> _heard = new();
    private readonly LiveTree _tree;
    private readonly LiveThings _things;
    private readonly CodeTaker _code;
    private readonly FileTaker _files;
    private readonly LiveFigureCounter _figures;
    private readonly LiveLook[] _looks;
    private volatile bool _isJoined, _isLeft;
    private GameWorld? _world;
    private Told? _told;
    private int _turn;

    private LiveHost(GameApplication application, string pipe)
    {
        _application = application;
        _pipe = new(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        _talk = new(_pipe, Hear, Left, what => Log.Warning($"From the editor: {what}."));
        (_tree, _things, _figures, _code, _files) = (new(_talk), new(_talk, application), new(_talk, application), new(_talk, application), new(_talk, application));
        _looks = [_tree.Lists, _things.Fields, _tree.Search];
        application.FrameStarting += Do;
        application.FrameDrawn += Look;
    }

    /// <summary>Has the game be looked into by the editor that listens at a pipe. It comes in beside the game, which begins at once.</summary>
    public static LiveHost Join(GameApplication application, string pipe)
    {
        var host = new LiveHost(application, pipe);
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
            if (!_isLeft) Log.Warning($"The editor cannot look into the game: {failure.Message}");
            Left();
            return;
        }
        _talk.Begin("talk with the editor");
        _isJoined = true;
        _application.Wake();
    }

    private void Hear(string kind, JsonElement message)
    {
        _heard.Enqueue((kind, message));
        _application.Wake();
    }

    private void Left()
    {
        _isLeft = true;
        _application.Wake();
    }

    // ---- Between two frames

    private bool _hasGreeted;

    /// <summary>Does what the editor asked for since the last frame.</summary>
    private void Do()
    {
        _figures.FrameBegan = Stopwatch.GetTimestamp();
        if (_isLeft)
        {
            LetGo();
            return;
        }
        if (_faults?.Take() == true) _application.IsHeld = true;
        if (!_isJoined) return;
        if (!_hasGreeted) Greet();
        while (_heard.TryDequeue(out var heard))
        {
            var (kind, message) = heard;
            try
            {
                Do(kind, message);
            }
            catch (Exception fault)
            {
                Log.Error($"The editor's \"{kind}\" could not be done: {fault}");
            }
            // It may have changed what is seen, also in a game that is held still.
            _application.DrawAgain();
        }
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
            if (_application.Graphics is { } graphics) json.WriteString("backend", graphics.Device.Backend.ToString());
            json.WriteStartArray("can");
            foreach (var can in (ReadOnlySpan<string>)["tree", "fields", "figures", "faults", LiveWire.Files]) json.WriteStringValue(can);
            if (CodeTaker.CanTake) json.WriteStringValue(LiveWire.Code);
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
            default: Core.Diagnostics.Live.Tell(kind, message); return;
        }
    }

    // ---- After a frame

    /// <summary>Looks at what the editor shows, a little in each frame.</summary>
    private void Look()
    {
        if (!_hasGreeted || _isLeft) return;
        TellState();
        _figures.Count();
        // An editor that does not read is told no more for now: it would only be old when it is read.
        if (_talk.IsBehind) return;
        var (began, share) = (Stopwatch.GetTimestamp(), _application.IsHeld ? HeldShare : FrameShare);
        foreach (var look in _looks)
            if (look.IsAwaited && share < AwaitedShare) share = AwaitedShare;
        // Each in its turn, so that a long one leaves time for the others.
        for (var idle = 0; idle < _looks.Length && Stopwatch.GetElapsedTime(began) < share; _turn = (_turn + 1) % _looks.Length) idle = _looks[_turn].Step() ? 0 : idle + 1;
    }

    private sealed record Told(int World, string[] Scenes, bool IsHeld, bool IsPaused, float Speed, bool IsPointerLocked, bool HasDebugger);

    /// <summary>Tells how the game stands, where that is otherwise than it was told.</summary>
    private void TellState()
    {
        var world = _application.State?.WorldIfActive;
        if (world != _world)
        {
            _world = world;
            _tree.Follow(world);
            _things.Follow(world);
        }
        var isPaused = world?.Paused == true;
        var scenes = _application.State?.LoadedScenes ?? [];
        if (_told is { } told && told.World == (world?.Number ?? 0) && told.IsHeld == _application.IsHeld && told.IsPaused == isPaused && told.Speed == _application.ToolSpeed
            && told.IsPointerLocked == _application.Input.Mouse.Locked && told.HasDebugger == Debugger.IsAttached && told.Scenes.Length == scenes.Count) return;
        Tell(new(world?.Number ?? 0, [.. scenes], _application.IsHeld, isPaused, _application.ToolSpeed, _application.Input.Mouse.Locked, Debugger.IsAttached));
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
        });
    }

    /// <summary>The editor is gone: the game runs on as it would by itself.</summary>
    private void LetGo()
    {
        _application.FrameStarting -= Do;
        _application.FrameDrawn -= Look;
        Core.Diagnostics.Live.SendBy(null);
        HoldAtFaults(false);
        if (!_hasGreeted) return;
        (_application.IsHeld, _application.ToolSpeed) = (false, 1);
    }

    /// <summary>Ends the talk; the editor hears that the game left.</summary>
    public void Dispose()
    {
        _isLeft = true;
        _talk.Dispose();
    }
}
