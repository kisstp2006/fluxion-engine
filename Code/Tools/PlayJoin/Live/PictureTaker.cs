// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Platform;
using Fluxion.Play;
using Fluxion.PlayPicture;
using Fluxion.Rhi;

namespace Fluxion.PlayJoin.Live;

/// <summary>Has the game drawn into the editor's pictures in the place of its window, and hear what the person does to them there.</summary>
internal sealed partial class PictureTaker(LiveTalk talk, GameApplication application) : IFrameTaker, IDisposable
{
    /// <summary>How long a frame is waited for that comes free, or that is shown. An editor that halts holds the game no longer.</summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromMilliseconds(100);
    /// <summary>What a frame waits while nobody has shown one of late, as where the editor's window is minimised: the game then goes on by its own clock.</summary>
    private static readonly TimeSpan OwnPace = TimeSpan.FromMilliseconds(16);
    /// <summary>For so long a game that waits for the card and not for the screen asks all the time whether it is done, and then only every now and then:
    /// a thread that sleeps comes back too late for one of several hundred frames a second.</summary>
    private static readonly TimeSpan KeenWait = TimeSpan.FromMilliseconds(4), Glance = TimeSpan.FromMilliseconds(1);
    private const int ConnectMilliseconds = 2000;

    private readonly ConcurrentQueue<PictureRecord> _done = new();
    private readonly ConcurrentQueue<int> _free = new();
    private readonly AutoResetEvent _isFree = new(false), _isShown = new(false);
    private PictureTalk? _frames;
    private string? _pipe;
    private volatile Images? _images;
    private int _image = -1;
    private bool _isPacedHere;
    private (CursorMode Mode, CursorShape Shape) _pointer;
    private TextArea? _typing;
    private PixelImage? _cursor;

    /// <summary>The pictures of one size.</summary>
    private sealed record Images(uint Set, Texture[] Pictures, SharedFence Fence)
    {
        /// <summary>The value of the last frame that was handed over, and what the editor was told that the card is through with.</summary>
        public uint Last, Told;
    }

    /// <summary>Whether this game can draw into another program's pictures.</summary>
    public static bool CanTake(GameApplication application) => OperatingSystem.IsWindows() && application.Graphics is { } graphics && (graphics.Device.Caps.Features & Features.OpensShared) != 0;

    /// <summary>Whether the editor shows the game now.</summary>
    public bool IsTaken => _images is not null;

    /// <summary>The editor gave other pictures, the first or of another size.</summary>
    public void Take(JsonElement message)
    {
        string? wrong = null;
        try
        {
            Open(message);
        }
        catch (Exception refused) when (refused is RhiException or PlatformException or IOException or TimeoutException or UnauthorizedAccessException or InvalidOperationException)
        {
            wrong = refused.Message;
            Log.Warning($"The game cannot be displayed in the editor and uses its own window: {wrong}");
            ShowItself();
        }
        talk.Send(LiveWire.Shown, json =>
        {
            json.WriteNumber("n", message.WholeOf("n"));
            if (wrong is not null) json.WriteString("wrong", wrong);
        });
    }

    private void Open(JsonElement message)
    {
        var handles = message.ListOf("images").Append(message.GetProperty("fence")).Select(handle => (nint)handle.GetInt64()).ToArray();
        var (width, height, name) = ((uint)message.WholeOf("width"), (uint)message.WholeOf("height"), message.TextOf("frames") ?? "");
        var device = application.Graphics?.Device ?? throw new InvalidOperationException("the game has no picture");
        var pictures = new List<Texture>();
        try
        {
            foreach (var handle in handles[..^1]) pictures.Add(device.OpenShared(handle, new() { Width = width, Height = height, Format = GraphicsDevice.ColorFormat }, "the editor's picture"));
            var fence = device.OpenSharedFence(handles[^1]);
            Connect(name);
            // Nobody hears of a picture of the ones before any more.
            var before = _images;
            _images = null;
            _free.Clear();
            for (var image = 0; image < pictures.Count; image++) _free.Enqueue(image);
            _images = new((uint)message.WholeOf("set"), [.. pictures], fence);
            application.ShowElsewhere(new Elsewhere { Width = width, Height = height, Scale = (float)message.NumberOf("scale", 1), Focused = message.IsSet("focused") }, this);
            LetGoOf(before);
        }
        catch (Exception) when (_images?.Pictures.SequenceEqual(pictures) != true)
        {
            foreach (var picture in pictures) device.Destroy(picture);
            throw;
        }
        finally
        {
            if (OperatingSystem.IsWindows())
                foreach (var handle in handles) CloseHandle(handle);
        }
    }

    private void Connect(string name)
    {
        if (_pipe == name) return;
        _frames?.Dispose();
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            pipe.Connect(ConnectMilliseconds);
        }
        catch (Exception)
        {
            pipe.Dispose();
            throw;
        }
        (_pipe, _pointer, _typing) = (name, default, null);
        _frames = new(pipe, Hear, () => { });
        _frames.Begin("the game's picture");
    }

    /// <summary>The game is in its own window again.</summary>
    public void ShowItself()
    {
        var before = _images;
        _images = null;
        application.ShowItself();
        LetGoOf(before);
    }

    private void LetGoOf(Images? images)
    {
        if (images is null || application.Graphics is not { } graphics) return;
        foreach (var picture in images.Pictures) graphics.Device.Destroy(picture);
        graphics.Device.Destroy(images.Fence);
    }

    // ---- What the editor says, from the reading thread

    private void Hear(PictureRecord said)
    {
        switch (said.Word)
        {
            case PictureWord.Free:
                if (_images is not { } images || images.Set != said.Set || said.Image >= images.Pictures.Length) return;
                _free.Enqueue((int)said.Image);
                _isFree.Set();
                return;
            case PictureWord.Tick:
                _isShown.Set();
                return;
            default:
                _done.Enqueue(said);
                application.Wake();
                return;
        }
    }

    // ---- Between two frames

    /// <summary>Hands the game what the person did since the last frame.</summary>
    public void Do()
    {
        while (_done.TryDequeue(out var said))
        {
            if (application.ShownElsewhere is not { } where) continue;
            if (said.Word == PictureWord.Focus) application.ShowElsewhere(where with { Focused = said.IsOn }, this);
            else if (said.Event is { Kind: not EventKind.None } happened) application.SendFromElsewhere(happened);
            // A game that is held still draws once more what an own tool of its may have changed by it.
            application.DrawAgain();
        }
    }

    /// <summary>Files were dropped on the picture.</summary>
    public void Drop(JsonElement message)
    {
        var files = message.ListOf("files").Where(file => file.ValueKind == JsonValueKind.String).Select(file => file.GetString()!).ToArray();
        if (files.Length > 0) application.DropFiles(files, message.NumberOf("x"), message.NumberOf("y"));
    }

    /// <summary>Tells what the game asks of the pointer and where it is typed into, where that is otherwise than it was told.</summary>
    public void Look()
    {
        if (!IsTaken || _frames is not { } frames) return;
        if (application.Window is { } window)
        {
            var pointer = (window.CursorMode, window.CursorShape);
            if (_pointer != pointer)
            {
                _pointer = pointer;
                frames.Send(new() { Word = PictureWord.PointerWanted, Set = (uint)pointer.CursorMode, Image = (uint)pointer.CursorShape });
            }
            TextArea? typing = window.TextInput ? window.TextInputArea : null;
            if (!Nullable.Equals(_typing, typing))
            {
                _typing = typing;
                var place = typing.GetValueOrDefault();
                frames.Send(new() { Word = PictureWord.Typing, Detail = PictureRecord.Yes(typing is not null), X = place.X, Y = place.Y, Width = place.Width, Height = place.Height });
            }
        }
        if (Nullable.Equals(_cursor, application.MousePicture)) return;
        _cursor = application.MousePicture;
        talk.Send(LiveWire.Cursor, json =>
        {
            if (_cursor is not { } picture) return;
            json.WriteNumber("width", picture.Width);
            json.WriteNumber("height", picture.Height);
            json.WriteNumber("x", picture.HotX);
            json.WriteNumber("y", picture.HotY);
            json.WriteBase64String("pixels", picture.Pixels);
        });
    }

    // ---- The frame

    Texture IFrameTaker.Next()
    {
        if (_images is not { } images) return default;
        var began = Stopwatch.GetTimestamp();
        while (!_free.TryDequeue(out _image))
        {
            var waited = Stopwatch.GetElapsedTime(began);
            if (waited > LongestWait) return default;
            TellReached(images);
            if (waited < KeenWait) Thread.Yield();
            else _isFree.WaitOne(Glance);
        }
        return images.Pictures[_image];
    }

    void IFrameTaker.Take(bool waits)
    {
        if (_images is not { } images || _frames is not { } frames) return;
        application.Graphics!.Device.Signal(images.Fence, ++images.Last);
        frames.Send(new() { Word = PictureWord.Ready, Set = images.Set, Image = (uint)_image, Value = images.Last });
        TellReached(images);
        // One that was shown while this was drawn counts: a game as fast as the screen never waits for two.
        if (waits) _isPacedHere = !_isShown.WaitOne(_isPacedHere ? OwnPace : LongestWait);
    }

    /// <summary>Tells how far the card is, by which the editor gives back what it will not show any more.</summary>
    private void TellReached(Images images)
    {
        var reached = (uint)Math.Min(application.Graphics!.Device.ValueOf(images.Fence), images.Last);
        if (reached <= images.Told) return;
        images.Told = reached;
        _frames?.Send(new() { Word = PictureWord.Reached, Set = images.Set, Value = reached });
    }

    public void Dispose() => _frames?.Dispose();

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
