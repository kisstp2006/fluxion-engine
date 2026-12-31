// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Film;

/// <summary>Writes a film on a thread of its own, while the game draws the next picture.</summary>
internal sealed class FilmWriter
{
    /// <summary>Pictures that wait to be written: more would only fill the memory.</summary>
    private const int MostWaiting = 3;
    private static readonly TimeSpan BetweenPreviews = TimeSpan.FromSeconds(0.5);

    private readonly FilmOrder _order;
    private readonly BlockingCollection<(byte[] Pixels, short[] Sound)> _coming = new(MostWaiting);
    private readonly ConcurrentBag<byte[]> _free = [];
    private readonly Thread _thread;
    private ExceptionDispatchInfo? _fault;

    public FilmWriter(FilmOrder order)
    {
        _order = order;
        _thread = new Thread(Run) { IsBackground = true, Name = "film" };
        _thread.Start();
    }

    /// <summary>What went wrong with writing it; null for nothing.</summary>
    public Exception? Fault => _fault?.SourceException;

    /// <summary>How many times the small picture was written that shows how far it is.</summary>
    public int Previews { get; private set; }

    /// <summary>Room for a picture.</summary>
    public byte[] NewPicture() => _free.TryTake(out var used) ? used : new byte[_order.Width * _order.Height * SmallPicture.BytesPerPixel];

    /// <summary>Waits where others wait already.</summary>
    public void Write(byte[] pixels, short[] sound)
    {
        try
        {
            _coming.Add((pixels, sound));
        }
        catch (InvalidOperationException) when (_fault is not null)
        {
            // It takes nothing more, and why is told at the end.
        }
    }

    /// <summary>Waits until all of it is written. What went wrong on the way is thrown here.</summary>
    public void Finish()
    {
        _coming.CompleteAdding();
        _thread.Join();
        _fault?.Throw();
    }

    private void Run()
    {
        try
        {
            using var file = FilmFile.Of(_order);
            var sinceLast = Stopwatch.StartNew();
            foreach (var (pixels, sound) in _coming.GetConsumingEnumerable())
            {
                file.Write(pixels, sound);
                if (_order.Preview is { } preview && (Previews == 0 || sinceLast.Elapsed > BetweenPreviews))
                {
                    SmallPicture.Save(preview, pixels, _order.Width, _order.Height);
                    Previews++;
                    sinceLast.Restart();
                }
                _free.Add(pixels);
            }
            file.Finish();
        }
        catch (Exception wrong)
        {
            _fault = ExceptionDispatchInfo.Capture(wrong);
            _coming.CompleteAdding();
        }
    }
}
