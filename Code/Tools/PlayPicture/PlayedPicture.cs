// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.IO.Pipes;
using Fluxion.Platform;
using Fluxion.Play;
using Fluxion.Rhi;

namespace Fluxion.PlayPicture;

/// <summary>What a game asks of the pointer over its picture: whether it is seen and free, and its shape.</summary>
public readonly record struct WantedPointer(CursorMode Mode, CursorShape Shape);

/// <summary>Where the caret stands in a game that is typed into, in its picture's pixels.</summary>
public readonly record struct TypedPlace(float X, float Y, float Width, float Height);

/// <summary>A running game's picture, to be drawn by the program that plays it in the place of the game's window.
/// <code>
/// using var picture = new PlayedPicture(device, play.Live);
/// picture.Came += shell.Redraw;
/// … each frame of this program:
/// picture.Fit(width, height, scale);
/// if (picture.Look() is { IsNone: false } shown) Draw(shown);
/// … and for what the person does to it:
/// picture.Focus(true);
/// picture.Send(happened);
/// </code>
/// The game draws straight into textures of this program's device, some of which are always free to it. A fence says when a frame is finished; it is
/// asked and never waited for, so a game that hangs, loses its device or is killed holds up no frame of this program. All but
/// <see cref="Came"/> is for the thread of the device.</summary>
public sealed class PlayedPicture : IDisposable
{
    /// <summary>What the game must be able to: see <see cref="LiveHello.Can"/>.</summary>
    public const string Ability = "pictures";
    /// <summary>One that is shown, one that the card may still show of the frame before, one that is finished and one that is drawn into.</summary>
    private const int ImagesOfSet = 4;
    /// <summary>A size is taken once it has rested this long: while a border is dragged the picture is stretched.</summary>
    private static readonly TimeSpan SizeRests = TimeSpan.FromMilliseconds(150);
    /// <summary>For so long after its last frame a game is taken to draw on by itself, and this program to draw with it.</summary>
    private static readonly TimeSpan Moves = TimeSpan.FromMilliseconds(250);

    private readonly Device _device;
    private readonly LiveGame _game;
    private readonly string _pipeName = PictureTalk.PipePrefix + Guid.NewGuid().ToString("N");
    private readonly NamedPipeServerStream _pipe;
    private readonly PictureTalk _talk;
    private readonly CancellationTokenSource _leaving = new();
    /// <summary>Of this program's device alone: how far the card is with the frames that show the pictures.</summary>
    private readonly SharedFence _own;
    private readonly List<PictureSet> _old = [];
    private ulong _turn;
    private int _lastSet;
    /// <summary>The one that is shown, and the one that is shown as soon as its first picture is there.</summary>
    private PictureSet? _shown, _coming;
    private (uint Width, uint Height, float Scale) _asked;
    private long _askedSince;
    private bool _isFocused;
    private long _lastReady;
    private volatile bool _isRefused, _isDisposed;

    /// <param name="device">One that can do <see cref="Features.MakesShared"/>, on the game's card: see <see cref="WhyNot"/>.</param>
    public PlayedPicture(Device device, LiveGame game)
    {
        (_device, _game) = (device, game);
        _own = device.CreateSharedFence();
        _pipe = new(_pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        _talk = new(_pipe, Hear, () => { });
        _ = Task.Run(LetInAsync);
    }

    /// <summary>Why a game that joined cannot be shown by this device; null where it can.</summary>
    public static NotShown? WhyNot(Device device, LiveHello game) =>
        (device.Caps.Features & Features.MakesShared) == 0 ? NotShown.DeviceMakesNone
        : game.Backend is null ? NotShown.GameHasNoPicture
        : !game.Can.Contains(Ability) ? NotShown.GameOpensNone
        : game.Card != 0 && device.Native?.AdapterLuid is { } card && card != game.Card ? NotShown.AnotherCard
        : null;

    /// <summary>A picture is there that was not shown yet: this program is to draw a frame. From another thread.</summary>
    public event Action? Came;

    /// <summary>Whether the game draws: this program then draws each of its frames too, as the game goes by them.</summary>
    public bool IsMoving => Volatile.Read(ref _lastReady) is not 0 and var last && Stopwatch.GetElapsedTime(last) < Moves;

    /// <summary>How long the game has given no picture; nothing before the first.</summary>
    public TimeSpan Silence => Volatile.Read(ref _lastReady) is not 0 and var last ? Stopwatch.GetElapsedTime(last) : TimeSpan.Zero;

    /// <summary>The game's graphics device stopped: nothing it draws arrives any more.</summary>
    public bool IsLost { get; private set; }

    /// <summary>Why the game did not take the pictures, in English; null where it did or was not asked yet.</summary>
    public string? Wrong { get; private set; }

    /// <summary>The size of the picture that is shown, in pixels, which lags behind that of <see cref="Fit"/>.</summary>
    public (uint Width, uint Height) Size => _shown is { } shown ? (shown.Width, shown.Height) : default;

    public WantedPointer Pointer { get; private set; }

    /// <summary>Where text is typed in the game; null while none is.</summary>
    public TypedPlace? Typing { get; private set; }

    /// <summary>The size the game is to have, asked for in every frame. It gets it once it has rested for a moment.</summary>
    /// <param name="scale">How large its writing is: 1 at 96 dots an inch.</param>
    public void Fit(uint width, uint height, float scale)
    {
        if (_isDisposed || _isRefused || width == 0 || height == 0) return;
        var asked = (width, height, scale);
        if (_asked != asked) (_asked, _askedSince) = (asked, Stopwatch.GetTimestamp());
        var newest = _coming ?? _shown;
        if (newest is { } made && (made.Width, made.Height, made.Scale) == asked) return;
        if (newest is not null && Stopwatch.GetElapsedTime(_askedSince) < SizeRests) return;
        Make(width, height, scale);
    }

    /// <summary>Whether <see cref="Fit"/> waits for the size to rest, so that this program has to draw again to have it taken.</summary>
    public bool IsFitting => !_isRefused && (_coming ?? _shown) is { } newest && (newest.Width, newest.Height, newest.Scale) != _asked;

    private void Make(uint width, uint height, float scale)
    {
        if (_game.Hello is not { } game) return;
        if (_coming is { } late) _old.Add(late);
        var set = _coming = new PictureSet(_device, ++_lastSet, width, height, scale, ImagesOfSet);
        if (set.HandlesFor(game.Process) is not { } handles)
        {
            // It ended meanwhile, which its own end says.
            _isRefused = true;
            return;
        }
        _ = AnswerAsync(_game.ShowInAsync(new(set.Number, width, height, scale, _isFocused, handles[..^1], handles[^1], _pipeName)));
    }

    private async Task AnswerAsync(Task<string?> asked)
    {
        if (await asked.ConfigureAwait(false) is not { } wrong || _isDisposed) return;
        (Wrong, _isRefused) = (wrong, true);
        Came?.Invoke();
    }

    /// <summary>The newest finished picture, whole, to be drawn in this frame alone; none until the first is there. Called once in each frame of this
    /// program, before it draws: the game goes by it.</summary>
    public Texture Look()
    {
        if (_isDisposed) return default;
        // All that was drawn up to now, the last frame with the picture it showed, is behind this.
        _device.Signal(_own, ++_turn);
        var done = _device.ValueOf(_own);
        if (_coming is { } coming && coming.Look(_turn, done, _talk))
        {
            if (_shown is { } before) _old.Add(before);
            (_shown, _coming) = (coming, null);
        }
        else _shown?.Look(_turn, done, _talk);
        IsLost = (_coming ?? _shown)?.IsLost == true;
        for (var index = _old.Count - 1; index >= 0; index--)
        {
            _old[index].Dispose();
            _old.RemoveAt(index);
        }
        if (!_talk.IsBehind) _talk.Send(new() { Word = PictureWord.Tick });
        return _shown?.Picture ?? default;
    }

    /// <summary>Whether the person's keys go to the game. Without them it lets go of all that is held down.</summary>
    public void Focus(bool on)
    {
        if (_isFocused == on) return;
        _isFocused = on;
        _talk.Send(new() { Word = PictureWord.Focus, Detail = PictureRecord.Yes(on) });
    }

    /// <summary>Has the game hear what the person did to its picture: a key, a character, the pointer's or a finger's doing, with places in the picture's
    /// pixels. Others are passed over.</summary>
    public void Send(in Event happened)
    {
        var record = PictureRecord.Of(happened);
        if (record.Word == PictureWord.None || record.Word == PictureWord.Pointer && _talk.IsBehind) return;
        _talk.Send(record);
    }

    // ---- What the game says, from the reading thread

    private async Task LetInAsync()
    {
        try
        {
            await _pipe.WaitForConnectionAsync(_leaving.Token).ConfigureAwait(false);
            _talk.Begin("a game's picture");
        }
        catch (Exception closed) when (closed is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // It is let go of before the game came.
        }
    }

    private void Hear(PictureRecord said)
    {
        switch (said.Word)
        {
            case PictureWord.Ready:
                SetOf(said.Set)?.Ready((int)said.Image, said.Value);
                Volatile.Write(ref _lastReady, Stopwatch.GetTimestamp());
                Came?.Invoke();
                return;
            case PictureWord.Reached:
                SetOf(said.Set)?.Reached(said.Value, _talk);
                return;
            case PictureWord.PointerWanted:
                Pointer = new((CursorMode)said.Set, (CursorShape)said.Image);
                Came?.Invoke();
                return;
            case PictureWord.Typing:
                Typing = said.IsOn ? new(said.X, said.Y, said.Width, said.Height) : null;
                Came?.Invoke();
                return;
        }
    }

    private PictureSet? SetOf(uint number) => _coming is { } coming && coming.Number == number ? coming : _shown is { } shown && shown.Number == number ? shown : null;

    /// <summary>Lets go of the pictures. The game is to be told where it is shown from now on (<see cref="LiveGame.ShowItself"/>), or ended.</summary>
    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        _leaving.Cancel();
        _talk.Dispose();
        _shown?.Dispose();
        _coming?.Dispose();
        foreach (var set in _old) set.Dispose();
        _device.Destroy(_own);
    }
}

/// <summary>Why a game's picture cannot be shown by another program.</summary>
public enum NotShown
{
    /// <summary>This program's device cannot share what it makes: only Direct3D 12 does.</summary>
    DeviceMakesNone,
    /// <summary>The game runs without a graphics device.</summary>
    GameHasNoPicture,
    /// <summary>The game's cannot open them, as OpenGL and software drawing, or the game is of an engine that did not know of it.</summary>
    GameOpensNone,
    /// <summary>The game draws on another card, and two cards share nothing.</summary>
    AnotherCard,
}
