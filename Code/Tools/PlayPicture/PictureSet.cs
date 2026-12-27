// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.PlayPicture;

/// <summary>The textures of one size that a game draws into by turns, with the fence that says how far it is. Who may touch which is said by records alone:
/// an image is the game's from the word that it is free until the word that it is ready, and then this program's.</summary>
internal sealed partial class PictureSet : IDisposable
{
    private readonly Device _device;
    private readonly Texture[] _images;
    private readonly SharedFence _fence;
    /// <summary>For the game's program; the last is the fence's.</summary>
    private readonly nint[] _handles;
    /// <summary>Handed over and not shown yet, oldest first. Two threads look at it: one that hears the game and the one that draws.</summary>
    private readonly List<(int Image, uint Value)> _ready = [];
    /// <summary>No more shown, but perhaps by a frame that the card is still at: free once this program's own fence has the value.</summary>
    private readonly List<(int Image, ulong Until)> _leaving = [];
    private int _shown = -1;

    public PictureSet(Device device, int number, uint width, uint height, float scale, int images)
    {
        (_device, Number, Width, Height, Scale) = (device, number, width, height, scale);
        _handles = new nint[images + 1];
        _images = new Texture[images];
        for (var index = 0; index < images; index++) _images[index] = device.CreateShared(new() { Width = width, Height = height, Format = Format.Rgba8Unorm }, out _handles[index], "a game's picture");
        _fence = device.CreateSharedFence(out _handles[images]);
    }

    public int Number { get; }
    public uint Width { get; }
    public uint Height { get; }
    public float Scale { get; }

    /// <summary>The game's device stopped: what it still had to draw is not drawn, whatever it said.</summary>
    public bool IsLost { get; private set; }

    /// <summary>None until the first is finished.</summary>
    public Texture Picture => _shown < 0 ? default : _images[_shown];

    /// <summary>The handles as the game's process has them, the fence's last; null where it is gone. They are that program's to close.</summary>
    public nint[]? HandlesFor(int process)
    {
        try
        {
            using var game = Process.GetProcessById(process);
            var there = new nint[_handles.Length];
            for (var index = 0; index < there.Length; index++)
                if (!DuplicateHandle(ThisProcess, _handles[index], game.SafeHandle.DangerousGetHandle(), out there[index], 0, false, SameAccess)) return null;
            return there;
        }
        catch (Exception gone) when (gone is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
        finally
        {
            CloseHandles();
        }
    }

    /// <summary>The game handed a frame over.</summary>
    public void Ready(int image, uint value)
    {
        if ((uint)image >= (uint)_images.Length) return;
        lock (_ready) _ready.Add((image, value));
    }

    /// <summary>The game's card has finished the frames up to one: those before it are not shown any more and go back at once, also while this program
    /// draws nothing.</summary>
    public void Reached(uint value, PictureTalk talk)
    {
        lock (_ready) FreeAllBefore(_ready.FindLastIndex(picture => picture.Value <= value), talk);
    }

    /// <summary>The newest finished picture becomes the one that is shown.</summary>
    /// <param name="turn">What this program's own fence will have once the card is through with all that was drawn up to now.</param>
    /// <param name="done">What it has.</param>
    /// <returns>Whether there is one to show.</returns>
    public bool Look(ulong turn, ulong done, PictureTalk talk)
    {
        var reached = _device.ValueOf(_fence);
        IsLost = reached == ulong.MaxValue;
        if (!IsLost)
            lock (_ready)
            {
                var newest = _ready.FindLastIndex(picture => picture.Value <= reached);
                if (newest >= 0)
                {
                    FreeAllBefore(newest, talk);
                    if (_shown >= 0) _leaving.Add((_shown, turn));
                    _shown = _ready[0].Image;
                    _ready.RemoveAt(0);
                }
            }
        for (var index = _leaving.Count - 1; index >= 0; index--)
        {
            if (_leaving[index].Until > done) continue;
            Free(_leaving[index].Image, talk);
            _leaving.RemoveAt(index);
        }
        return _shown >= 0;
    }

    private void FreeAllBefore(int newest, PictureTalk talk)
    {
        for (var index = 0; index < newest; index++) Free(_ready[index].Image, talk);
        if (newest > 0) _ready.RemoveRange(0, newest);
    }

    private void Free(int image, PictureTalk talk) => talk.Send(new() { Word = PictureWord.Free, Set = (uint)Number, Image = (uint)image });

    private void CloseHandles()
    {
        foreach (ref var handle in _handles.AsSpan())
        {
            if (handle != 0) CloseHandle(handle);
            handle = 0;
        }
    }

    public void Dispose()
    {
        CloseHandles();
        foreach (var image in _images) _device.Destroy(image);
        _device.Destroy(_fence);
    }

    private const nint ThisProcess = -1;
    private const uint SameAccess = 2;

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DuplicateHandle(nint from, nint handle, nint to, out nint there, uint access, [MarshalAs(UnmanagedType.Bool)] bool isInherited, uint options);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
