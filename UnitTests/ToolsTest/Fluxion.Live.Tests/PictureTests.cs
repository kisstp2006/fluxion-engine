// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using Fluxion.Platform;
using Fluxion.Play;
using Fluxion.PlayPicture;
using Fluxion.Rhi;
using static Fluxion.Live.Tests.Program;
using Backend = Fluxion.Rhi.Backend;

namespace Fluxion.Live.Tests;

/// <summary>A game's picture shown by another program: this one, which draws nothing but asks for each picture as an editor does.</summary>
internal static partial class PictureTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);
    private const float Scale = 1.5f;

    /// <summary>What the person does gets over as it was.</summary>
    public static void Records()
    {
        Same(Marshal.SizeOf<PictureRecord>(), PictureRecord.Bytes, "a record has the size that is read");
        foreach (var happened in (Event[])
                 [
                     new() { Kind = EventKind.Key, Key = new() { Key = Key.A, VirtualKey = Key.Q, Scancode = 30, Action = KeyAction.Repeat, Mods = Mods.AltGraph | Mods.Shift } },
                     new() { Kind = EventKind.Char, Character = new() { Codepoint = 0x1F600, Mods = Mods.CapsLock } },
                     new() { Kind = EventKind.MouseButton, Button = new() { Button = MouseButton.Button5, Action = KeyAction.Press, Mods = Mods.Control, X = 12.5, Y = -3, DoubleClick = true } },
                     new() { Kind = EventKind.MouseButton, Button = new() { Button = MouseButton.Left, Action = KeyAction.Release, FromTouch = true } },
                     new() { Kind = EventKind.Cursor, Cursor = new() { X = 1919.25, Y = 7, Dx = -4, Dy = 0.5, FromTouch = true } },
                     new() { Kind = EventKind.CursorEnter, State = new() { Value = true } },
                     new() { Kind = EventKind.Scroll, Scroll = new() { X = 0.25, Y = -1, Mods = Mods.Alt } },
                     new() { Kind = EventKind.Touch, Touch = new() { Finger = 3, Phase = TouchPhase.Up, X = 5, Y = 6, Pressure = 0.5f } },
                 ])
        {
            var there = PictureRecord.Of(happened).Event;
            Check(Bytes(happened).SequenceEqual(Bytes(there)), $"{happened.Kind} is heard as it was done");
        }
        Same(PictureRecord.Of(new() { Kind = EventKind.Close }).Word, PictureWord.None, "what is the window's own is not sent");
        Same(new PictureRecord { Word = (PictureWord)999 }.Event.Kind, EventKind.None, "what is not known is nothing");
    }

    private static byte[] Bytes(Event happened) => MemoryMarshal.AsBytes(new ReadOnlySpan<Event>(in happened)).ToArray();

    /// <summary>A game on each interface that can, and the ways its picture comes and goes.</summary>
    public static void Shown()
    {
        if (OpenDevice() is not { } device) return;
        using (device)
            foreach (var backend in (Backend[])[Backend.D3D12, Backend.D3D11, Backend.Vulkan])
            {
                using var played = new Played(device, backend, isShownHere: true);
                if (!played.Joins()) continue;
                Whole(played, backend);
            }
    }

    private static Device? OpenDevice()
    {
        if (!OperatingSystem.IsWindows()) return null;
        try
        {
            var device = Device.Open(new DeviceDesc { Backend = Backend.D3D12 });
            if ((device.Caps.Features & Features.MakesShared) != 0) return device;
            device.Dispose();
        }
        catch (RhiException)
        {
            // As on a computer without a card.
        }
        Console.WriteLine("  no device here shares pictures: a game's picture is not looked at");
        return null;
    }

    private static void Whole(Played played, Backend backend)
    {
        var name = backend.ToString();
        played.Until(() => played.Pixel() is { } first && first[0] == 0 && first[3] == 255, name + ": its picture comes");
        Check(!played.HasWindowOnScreen(), name + ": and no window does");
        Same(played.Picture.Size, ((uint)640, (uint)360), name + ": in the size that was asked for");

        var (blue, others) = (played.Pixel()![2], new HashSet<byte>());
        for (var frame = 0; frame < 60; frame++) others.Add(played.Turn()![2]);
        Check(others.Count > 40, $"{name}: each frame here shows another of its frames: {others.Count} of 60, from {blue}");

        played.Picture.Focus(true);
        played.Press(Key.A);
        played.Until(() => played.Pixel()![0] == ShownGame.RedOfKey, name + ": it hears a key");
        played.Picture.Send(new() { Kind = EventKind.Cursor, Cursor = new() { X = 400, Y = 20 } });
        played.Until(() => played.Pixel()![1] == 400 / ShownGame.PixelsOfGreen, name + ": and where the pointer is");
        played.Press(Key.L);
        played.Until(() => played.Picture.Pointer.Mode == CursorMode.Disabled, name + ": it says that it has the pointer to itself");
        played.Press(Key.L);
        played.Until(() => played.Picture.Pointer.Mode == CursorMode.Normal, name + ": and when it is free again");
        played.Press(Key.T);
        played.Until(() => played.Picture.Typing is not null, name + ": and that text is typed in it");
        played.Live.Drop([@"C:\Képek\a.png", "b.txt"], 12, 34);
        played.Until(() => played.Has(@"dropped C:\Képek\a.png,b.txt at 12,34"), name + ": files are dropped on it");

        (played.Width, played.Height) = (801, 451);
        played.Turn();
        Same(played.Picture.Size, ((uint)640, (uint)360), name + ": the older picture stays while the size changes");
        played.Until(() => played.Picture.Size == (801, 451) && played.Pixel()![0] > 0, name + ": and then it has the new one");
        played.Press(Key.S);
        played.Until(() => played.Has($"stands at (801, 451), {name}"), name + ": which it knows");

        // Nothing here is held up by a game that hangs.
        played.Press(Key.H);
        played.Until(() => played.Picture.Silence > ShownGame.Hangs / 2, name + ": it hangs");
        var longest = 0.0;
        for (var frame = 0; frame < 20; frame++)
        {
            var began = Stopwatch.GetTimestamp();
            played.Look();
            longest = Math.Max(longest, Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            Thread.Sleep(5);
        }
        Check(longest < 16, $"{name}: which holds up no frame here: {longest:0.0} ms");
        played.Until(() => played.Picture.Silence < TimeSpan.FromMilliseconds(100), name + ": and goes on");

        // Nobody draws here: it goes on by its own clock.
        var before = played.FramesOfGame();
        Thread.Sleep(1000);
        var alone = played.FramesOfGame() - before;
        Check(alone is > 30 and < 120, $"{name}: a game that nobody looks at runs on: {alone} frames in a second");

        played.Live.ShowItself();
        played.Until(played.HasWindowOnScreen, name + ": it has its own window when it is told so");
        played.Picture.Dispose();
        played.ShowAgain();
        played.Until(() => played.Pixel() is not null && !played.HasWindowOnScreen(), name + ": and is shown here again");
        Same(played.Stop(), new PlayEnd(PlayOutcome.Stopped, 0), name + ": it ends as it should");
        Same(played.Device.Diagnostics, "", name + ": the device here is well");
    }

    /// <summary>A game whose picture nobody takes comes up in its own window, and so does one that cannot open what it is given.</summary>
    public static void NotShown()
    {
        if (OpenDevice() is not { } device) return;
        using (device)
        {
            using (var alone = new Played(device, Backend.D3D11, isShownHere: false))
                if (alone.Joins())
                {
                    alone.Until(alone.HasWindowOnScreen, "a game that is given no pictures has its own window");
                    Check(alone.Has("The editor does not show the game's picture"), "and says why");
                    Check(alone.Live.ShowInAsync(new(1, 64, 64, 1, false, [0x4, 0x8], 0xC, "fluxion-picture-none")).WaitAsync(Patience).GetAwaiter().GetResult() is { Length: > 0 }, "pictures that are none are refused");
                    Check(alone.HasWindowOnScreen(), "and it stays in its window");
                }
            using var killed = new Played(device, Backend.D3D12, isShownHere: true);
            if (!killed.Joins()) return;
            killed.Until(() => killed.Pixel() is not null, "another game is shown");
            killed.Session.Dispose();
            killed.Until(() => killed.Live.HasLeft, "it is killed");
            for (var frame = 0; frame < 10; frame++) killed.Turn();
            Same(device.Diagnostics, "", "which does nothing to the device here");
        }
    }

    /// <summary>How fast a game is that waits for nothing, in its own window and here.</summary>
    public static void Speed()
    {
        if (OpenDevice() is not { } device) return;
        using (device)
            foreach (var backend in (Backend[])[Backend.D3D12, Backend.D3D11, Backend.Vulkan])
            {
                using var played = new Played(device, backend, isShownHere: true) { Width = 1920, Height = 1080 };
                if (!played.Joins()) continue;
                played.Until(() => played.Pixel() is not null, "shown");
                played.Picture.Focus(true);
                var paced = PerSecond(played);
                played.Session.Send("renderer.vsync false");
                Console.WriteLine($"  {backend}: with the screen {paced:0}, without {PerSecond(played):0} frames a second");
            }
    }

    private static double PerSecond(Played played)
    {
        played.Rest(0.5);
        var (before, began) = (played.FramesOfGame(), Stopwatch.GetTimestamp());
        played.Rest(2);
        return (played.FramesOfGame() - before) / Stopwatch.GetElapsedTime(began).TotalSeconds;
    }

    /// <summary>A game that is played, and this program's frames that show it.</summary>
    private sealed partial class Played : IDisposable
    {
        private static readonly TimeSpan Frame = TimeSpan.FromSeconds(1 / 60.0);
        private readonly string _folder = Directory.CreateTempSubdirectory("Fluxion live Égi út ").FullName;
        private readonly bool _isShownHere;
        private readonly List<string> _said = [];
        private byte[] _pixels = [];
        private byte[]? _pixel;

        public Played(Device device, Backend backend, bool isShownHere)
        {
            (Device, _isShownHere) = (device, isShownHere);
            Session = new(new PlayOptions
            {
                ProjectFolder = _folder, Program = typeof(Played).Assembly.Location, ShownOnCard = device.Native!.Value.AdapterLuid,
                Arguments = ["--user", Path.Combine(_folder, "user"), "--backend", backend.ToString()], Environment = new Dictionary<string, string> { [ShownGame.Variable] = "1" },
            });
            Session.Said += line => { lock (_said) _said.Add(line.Text); };
        }

        public Device Device { get; }
        public PlaySession Session { get; }
        public LiveGame Live => Session.Live;
        public PlayedPicture Picture { get; private set; } = null!;
        public uint Width { get; set; } = 640;
        public uint Height { get; set; } = 360;

        /// <summary>Starts it; false where its card is another, as in a computer that has none.</summary>
        public bool Joins()
        {
            Session.Start();
            Check(Live.Joined.WaitAsync(Patience).GetAwaiter().GetResult(), "a game with a window joins: " + string.Join('\n', _said));
            if (PlayedPicture.WhyNot(Device, Live.Hello!) is { } why)
            {
                Console.WriteLine($"  a game that draws with {Live.Hello!.Backend} is not looked at: {why}");
                return false;
            }
            if (_isShownHere) ShowAgain();
            return true;
        }

        public void ShowAgain() => (Picture, _pixel) = (new(Device, Live), null);

        /// <summary>What a frame of this program does for the picture.</summary>
        public Texture Look()
        {
            Picture.Fit(Width, Height, Scale);
            return Picture.Look();
        }

        /// <summary>A frame of this program: the first pixel of the picture that is shown in it, once all are found to be as that one.</summary>
        public byte[]? Turn()
        {
            Thread.Sleep(Frame);
            if (!_isShownHere) return null;
            var shown = Look();
            if (shown.IsNone) return null;
            Array.Resize(ref _pixels, (int)(Picture.Size.Width * Picture.Size.Height * 4));
            Device.ReadTexture(shown, _pixels);
            var words = MemoryMarshal.Cast<byte, uint>(_pixels);
            if (words.ContainsAnyExcept(words[0])) throw new InvalidOperationException("check failed: a picture is shown that is not whole");
            return _pixel = _pixels[..4];
        }

        public byte[]? Pixel() => _pixel;

        public void Until(Func<bool> isSo, string what)
        {
            for (var watch = Stopwatch.StartNew(); !isSo(); Turn())
            {
                string said;
                lock (_said) said = string.Join('\n', _said);
                if (watch.Elapsed > Patience) throw new TimeoutException($"waited in vain until {what}; {Live.Hello}; {(_isShownHere ? Picture.Wrong : "")}\n{said}");
            }
            Check(true, what);
        }

        public void Rest(double seconds)
        {
            for (var watch = Stopwatch.StartNew(); watch.Elapsed.TotalSeconds < seconds; Thread.Sleep(Frame)) Look();
        }

        public void Press(Key key)
        {
            foreach (var action in (KeyAction[])[KeyAction.Press, KeyAction.Release]) Picture.Send(new() { Kind = EventKind.Key, Key = new() { Key = key, VirtualKey = key, Action = action } });
        }

        public bool Has(string text)
        {
            lock (_said) return _said.Exists(line => line.Contains(text, StringComparison.Ordinal));
        }

        /// <summary>How many frames it says to have made. Nothing is drawn here meanwhile.</summary>
        public long FramesOfGame()
        {
            int before;
            lock (_said) before = _said.Count;
            Press(Key.S);
            for (var watch = Stopwatch.StartNew(); watch.Elapsed < Patience; Thread.Sleep(1))
                lock (_said)
                    if (_said.Skip(before).FirstOrDefault(line => line.EndsWith(" frames", StringComparison.Ordinal)) is { } line) return long.Parse(line.Split(' ')[^2]);
            throw new TimeoutException("the game does not say how many frames it made");
        }

        public PlayEnd Stop() => Session.StopAsync().WaitAsync(Patience).GetAwaiter().GetResult();

        /// <summary>Whether Windows shows a window of the game's.</summary>
        public bool HasWindowOnScreen()
        {
            var (isFound, process) = (false, (uint)Session.ProcessId);
            EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out var owner);
                isFound |= owner == process && IsWindowVisible(window);
                return !isFound;
            }, 0);
            return isFound;
        }

        public void Dispose()
        {
            if (Picture is not null) Picture.Dispose();
            Session.Dispose();
            Session.Completion.WaitAsync(Patience).GetAwaiter().GetResult();
            Directory.Delete(_folder, recursive: true);
        }

        [return: MarshalAs(UnmanagedType.Bool)]
        private delegate bool Looked(nint window, nint own);

        [DllImport("user32")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(Looked look, nint own);

        [DllImport("user32")]
        private static extern uint GetWindowThreadProcessId(nint window, out uint process);

        [DllImport("user32")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(nint window);
    }
}
