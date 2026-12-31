// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Commands;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Film;

/// <summary>Makes a film of the game that runs here: every frame of it counts as the same time however long it takes, so that nothing stutters. The game stands still until all that
/// its first picture needs is there, runs unseen up to where the film begins, and ends with it.</summary>
internal sealed class FilmRun
{
    /// <summary>The first step shows the time that a picture begins at, and nothing goes on in it; but things begin only in one that lasts, so it is this part of one.</summary>
    private const float NoTime = 1e-4f;
    /// <summary>A picture whose light never comes to rest is taken as it is after so many.</summary>
    private const int MostWaiting = 1200;
    /// <summary>For so long before the film begins the game is drawn too, though nobody sees it: what gathers from picture to picture, as light and smoke, has its past then.</summary>
    private const double DrawnBefore = 2;

    private readonly FilmOrder _order;
    private readonly GameApplication _game;
    private readonly GraphicsDevice _graphics;
    private readonly FilmWriter _writer;
    private readonly ExposedPicture _exposed;
    private readonly byte[] _seen;
    private readonly float[] _mixed;
    private readonly List<short> _sound = [];
    /// <summary>For how many of a picture's steps the shutter is open, and how many run before the first picture, and before the first that is drawn.</summary>
    private readonly int _open;
    private readonly long _before, _undrawn;
    private readonly double _samplesPerStep;
    private int _waited, _step, _picture = 1;
    private long _steps, _samples;
    private bool _hasBegun, _isRolling, _isPaused, _isStopped;

    /// <summary>Has the game that this program is about to start be filmed.</summary>
    public static void WaitForGame(FilmOrder order)
    {
        GameApplicationOptions.Starting += Take;
        GameApplication.Opened += Begin;

        // Once: a program may make another application after its game.
        void Take(GameApplicationOptions options)
        {
            GameApplicationOptions.Starting -= Take;
            (options.IsFilmed, options.StartsHeld, options.Backend) = (true, true, Platform.Backend.None);
            (options.Width, options.Height, options.FixedFrameSeconds) = ((uint)order.Width, (uint)order.Height, (float)(1 / (order.Rate * order.Steps)));
        }

        void Begin(GameApplication game)
        {
            GameApplication.Opened -= Begin;
            _ = new FilmRun(game, order);
        }
    }

    private FilmRun(GameApplication game, FilmOrder order)
    {
        (_game, _order) = (game, order);
        _graphics = game.Graphics ?? throw new InvalidOperationException("The film needs a graphics device.");
        _open = Math.Clamp((int)Math.Ceiling(order.Steps * order.Shutter / FilmOrder.FullTurn), 1, order.Steps);
        _before = (long)Math.Round(order.From * order.Rate) * order.Steps;
        _undrawn = _before - (long)(DrawnBefore * order.Rate * order.Steps);
        _samplesPerStep = FilmFile.SoundRate / (order.Rate * order.Steps);
        _mixed = new float[((int)_samplesPerStep + 1) * FilmFile.Channels];
        _exposed = new(order.Width, order.Height);
        _seen = new byte[order.Width * order.Height * SmallPicture.BytesPerPixel];
        _writer = new(order);
        game.ToolSpeed = NoTime;
        game.Console.Add(new ConsoleCommand(FilmWire.Pause, "Pauses the film that is being saved: film.pause on|off", (_, words) => _isPaused = words is ["on"]));
        game.Console.Add(new ConsoleCommand(FilmWire.Stop, "Ends the film that is being saved with the current picture", (_, _) => _isStopped = true));
        game.FrameDrawn += Look;
        Tell(FilmPhase.Preparing);
    }

    /// <summary>After each frame.</summary>
    private void Look()
    {
        if (_isStopped || _writer.Fault is not null || _game.QuitRequested) Finish();
        else if (_isPaused) StandStill();
        else if (_isRolling) Roll();
        // It stands still from the first frame on that has a world.
        else if (_game.IsHeld)
        {
            Prepare();
            if (HasAll() || _waited++ > MostWaiting) Start();
            else _game.DrawAgain();
        }
    }

    /// <summary>The next frame is the same once more, and so is the picture that was drawn: it is taken when the film goes on.</summary>
    private void StandStill()
    {
        const int Moment = 50;
        _game.IsHeld = true;
        Thread.Sleep(Moment);
    }

    /// <summary>The first time that the scene stands.</summary>
    private void Prepare()
    {
        if (_hasBegun) return;
        _hasBegun = true;
        foreach (var part in _game.Filmed) part.BeginFilm(_order.Quality);
    }

    /// <summary>Whether all is there that the first picture needs.</summary>
    private bool HasAll()
    {
        if (_game.Resources.Loading.Pending > 0) return false;
        foreach (var part in _game.Filmed)
            if (!part.IsReadyForFilm) return false;
        return true;
    }

    /// <summary>The film's time begins with the next frame.</summary>
    private void Start()
    {
        foreach (var command in _order.Begin) _game.Console.Execute(command);
        (_isRolling, _game.IsHeld, _game.IsUnseen) = (true, false, _undrawn > 0);
        BeginStep();
    }

    /// <summary>What draws is told which part of a picture the next frame is.</summary>
    private void BeginStep()
    {
        foreach (var part in _game.Filmed) part.BeginStep(_step, _open);
    }

    /// <summary>A step was run, and drawn where it is to be seen.</summary>
    private void Roll()
    {
        // What was asked for on the way is there before the picture is taken.
        if (!_game.IsUnseen && _game.Resources.Loading.Pending > 0)
        {
            _game.IsHeld = true;
            return;
        }
        (_game.IsHeld, _game.ToolSpeed) = (false, 1);
        var isFilmed = _steps >= _before;
        _steps++;
        Mix(isFilmed);
        _game.IsUnseen = _steps < _undrawn;
        if (isFilmed) Expose();
        else if (_steps % _order.Steps == 0) Tell(FilmPhase.Preparing);
        BeginStep();
    }

    private void Expose()
    {
        if (_step < _open)
        {
            _graphics.ReadPixels(_seen);
            _exposed.Expose(_seen);
        }
        if (++_step < _order.Steps)
        {
            Tell(FilmPhase.Rendering);
            return;
        }
        var picture = _writer.NewPicture();
        _exposed.Develop(picture);
        _writer.Write(picture, [.. _sound]);
        _sound.Clear();
        _step = 0;
        if (_picture == _order.Count) Finish();
        else
        {
            _picture++;
            Tell(FilmPhase.Rendering);
        }
    }

    /// <summary>What sounds during a step.</summary>
    private void Mix(bool isKept)
    {
        if (!_order.HasSound) return;
        var till = (long)Math.Floor(_steps * _samplesPerStep);
        var mixed = _mixed.AsSpan(0, (int)(till - _samples) * FilmFile.Channels);
        _samples = till;
        mixed.Clear();
        foreach (var part in _game.Filmed) part.AddSound(FilmFile.Channels, FilmFile.SoundRate, mixed);
        if (!isKept) return;
        foreach (var sample in mixed) _sound.Add((short)Math.Round(Math.Clamp(sample, -1, 1) * short.MaxValue));
    }

    /// <summary>All its pictures are there, or it was stopped, or the game ended by itself: what there is of it is a film.</summary>
    private void Finish()
    {
        _game.FrameDrawn -= Look;
        Tell(FilmPhase.Finishing);
        try
        {
            _writer.Finish();
            Tell(FilmPhase.Done);
        }
        catch (Exception wrong)
        {
            Log.Error($"The film could not be saved: {wrong}");
            Tell(FilmPhase.Failed, wrong.Message);
        }
        _game.RequestQuit();
    }

    private void Tell(FilmPhase phase, string? fault = null) =>
        Console.Out.WriteLine(FilmWire.Write(new FilmState(phase, _picture, _order.Count, Math.Min(_step + 1, _order.Steps), _order.Steps, _writer.Previews, fault)));
}
