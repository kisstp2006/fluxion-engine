// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Fluxion.Platform;

namespace Fluxion.PlayPicture;

/// <summary>What a <see cref="PictureRecord"/> says. A number is never given another meaning, and one that a side does not know, it skips.</summary>
enum PictureWord : ushort
{
    None,
    /// <summary>Of the game: the frame <see cref="PictureRecord.Value"/> of a set is handed to the card, in one of its images. It may be shown once the set's
    /// fence has that value.</summary>
    Ready,
    /// <summary>Of the game: the card has finished all frames of a set up to this one.</summary>
    Reached,
    /// <summary>Of the editor: an image of a set may be drawn into again.</summary>
    Free,
    /// <summary>Of the editor: it begins a frame, which is what a game that waits for the screen waits for.</summary>
    Tick,
    /// <summary>Of the editor: what the person did to the picture.</summary>
    Key, Character, Button, Pointer, PointerEnters, Wheel, Touch,
    /// <summary>Of the editor: the person's keys go to the game, or no more.</summary>
    Focus,
    /// <summary>Of the game: what it asks of the pointer, a <see cref="CursorMode"/> and a <see cref="CursorShape"/>.</summary>
    PointerWanted,
    /// <summary>Of the game: text is typed in it, or no more, and where the caret is.</summary>
    Typing,
}

/// <summary>What the game and the editor say to each other many times a second while the editor shows the game's picture, over a pipe beside that of
/// the talk: records of one size, whose fields mean what <see cref="Word"/> says. Both sides are compiled with this file.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
struct PictureRecord
{
    public const int Bytes = 32;
    private const int ModsAt = 8;
    private const uint IsDouble = 1, IsFromTouch = 2;

    public PictureWord Word;
    /// <summary>Yes or no, or an act with what was held down in the upper half.</summary>
    public ushort Detail;
    public uint Set, Image, Value;
    public float X, Y, Width, Height;

    public readonly bool IsOn => Detail != 0;

    /// <summary>What the person did, as the game's window would tell it. Nothing for an event that is of no use there.</summary>
    public static PictureRecord Of(in Event happened) => happened.Kind switch
    {
        EventKind.Key => new() { Word = PictureWord.Key, Detail = Act(happened.Key.Action, happened.Key.Mods), Set = (uint)happened.Key.Key, Image = (uint)happened.Key.VirtualKey, Value = happened.Key.Scancode },
        EventKind.Char => new() { Word = PictureWord.Character, Detail = Act(0, happened.Character.Mods), Value = happened.Character.Codepoint },
        EventKind.MouseButton => new()
        {
            Word = PictureWord.Button, Detail = Act(happened.Button.Action, happened.Button.Mods), Set = (uint)happened.Button.Button,
            Image = (happened.Button.DoubleClick ? IsDouble : 0) | (happened.Button.FromTouch ? IsFromTouch : 0), X = (float)happened.Button.X, Y = (float)happened.Button.Y,
        },
        EventKind.Cursor => new() { Word = PictureWord.Pointer, Detail = Yes(happened.Cursor.FromTouch), X = (float)happened.Cursor.X, Y = (float)happened.Cursor.Y, Width = (float)happened.Cursor.Dx, Height = (float)happened.Cursor.Dy },
        EventKind.CursorEnter => new() { Word = PictureWord.PointerEnters, Detail = Yes(happened.State.Value) },
        EventKind.Scroll => new() { Word = PictureWord.Wheel, Detail = Act(0, happened.Scroll.Mods), X = (float)happened.Scroll.X, Y = (float)happened.Scroll.Y },
        EventKind.Touch => new() { Word = PictureWord.Touch, Detail = (ushort)happened.Touch.Phase, Set = happened.Touch.Finger, X = (float)happened.Touch.X, Y = (float)happened.Touch.Y, Width = happened.Touch.Pressure },
        _ => default,
    };

    /// <summary>The event that <see cref="Of"/> made this of; none of a record that is no act of the person's.</summary>
    public readonly Event Event => Word switch
    {
        PictureWord.Key => new() { Kind = EventKind.Key, Key = new() { Key = (Key)Set, VirtualKey = (Key)Image, Scancode = Value, Action = Action, Mods = Mods } },
        PictureWord.Character => new() { Kind = EventKind.Char, Character = new() { Codepoint = Value, Mods = Mods } },
        PictureWord.Button => new()
        {
            Kind = EventKind.MouseButton,
            Button = new() { Button = (MouseButton)Set, Action = Action, Mods = Mods, X = X, Y = Y, DoubleClick = (Image & IsDouble) != 0, FromTouch = (Image & IsFromTouch) != 0 },
        },
        PictureWord.Pointer => new() { Kind = EventKind.Cursor, Cursor = new() { X = X, Y = Y, Dx = Width, Dy = Height, FromTouch = IsOn } },
        PictureWord.PointerEnters => new() { Kind = EventKind.CursorEnter, State = new() { Value = IsOn } },
        PictureWord.Wheel => new() { Kind = EventKind.Scroll, Scroll = new() { X = X, Y = Y, Mods = Mods } },
        PictureWord.Touch => new() { Kind = EventKind.Touch, Touch = new() { Finger = Set, Phase = (TouchPhase)Detail, X = X, Y = Y, Pressure = Width } },
        _ => default,
    };

    private readonly KeyAction Action => (KeyAction)(Detail & (1 << ModsAt) - 1);
    private readonly Mods Mods => (Mods)(Detail >> ModsAt);

    private static ushort Act(KeyAction action, Mods mods) => (ushort)((int)action | (int)mods << ModsAt);
    public static ushort Yes(bool value) => value ? (ushort)1 : (ushort)0;
}

/// <summary>One end of the pipe that the records go through. It reads and writes on threads of its own: neither a frame of the game nor one of the editor
/// waits for the other side, which may stand still in a debugger.</summary>
sealed class PictureTalk : IDisposable
{
    /// <summary>What names the pipe, before a part that is another for each.</summary>
    public const string PipePrefix = "fluxion-picture-";
    private const int MostAtOnce = 64;
    /// <summary>So many that wait to be written are more than another side leaves that is alive.</summary>
    private const int MuchWaiting = 256;

    private readonly Stream _pipe;
    private readonly Action<PictureRecord> _hear;
    private readonly Action _left;
    private readonly BlockingCollection<PictureRecord> _sending = [];
    private int _isOver;

    /// <param name="hear">Takes each record, one at a time, from the reading thread.</param>
    /// <param name="left">Called once, from there too, when the other side is gone or this one was let go of.</param>
    public PictureTalk(Stream pipe, Action<PictureRecord> hear, Action left) => (_pipe, _hear, _left) = (pipe, hear, left);

    /// <summary>The other side does not read what it is told: what is soon followed by a newer one is not worth sending.</summary>
    public bool IsBehind => _sending.Count > MuchWaiting;

    /// <param name="name">What the threads are called in a debugger.</param>
    public void Begin(string name)
    {
        new Thread(WriteAll) { IsBackground = true, Name = name + ", writing", Priority = ThreadPriority.AboveNormal }.Start();
        new Thread(ReadAll) { IsBackground = true, Name = name + ", reading", Priority = ThreadPriority.AboveNormal }.Start();
    }

    /// <summary>Sends a record, from any thread; it does not wait for it. One said after the end is lost.</summary>
    public void Send(in PictureRecord record)
    {
        try
        {
            _sending.Add(record);
        }
        catch (InvalidOperationException)
        {
            // The talk is over.
        }
    }

    private void WriteAll()
    {
        var together = new PictureRecord[MostAtOnce];
        try
        {
            foreach (var first in _sending.GetConsumingEnumerable())
            {
                together[0] = first;
                var count = 1;
                while (count < MostAtOnce && _sending.TryTake(out together[count])) count++;
                _pipe.Write(MemoryMarshal.AsBytes(together.AsSpan(0, count)));
            }
        }
        catch (Exception)
        {
            // The other side is gone, which the reading says.
        }
    }

    private void ReadAll()
    {
        var (held, used) = (new byte[PictureRecord.Bytes * MostAtOnce], 0);
        try
        {
            while (_pipe.Read(held, used, held.Length - used) is > 0 and var read)
            {
                used += read;
                var whole = used - used % PictureRecord.Bytes;
                foreach (var record in MemoryMarshal.Cast<byte, PictureRecord>(held.AsSpan(0, whole))) _hear(record);
                held.AsSpan(whole, used - whole).CopyTo(held);
                used -= whole;
            }
        }
        catch (Exception closed) when (closed is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException or AggregateException)
        {
            // As at its end.
        }
        Dispose();
        _left();
    }

    /// <summary>Ends the talk; what was not written yet is lost.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isOver, 1) != 0) return;
        _sending.CompleteAdding();
        _pipe.Dispose();
    }
}
