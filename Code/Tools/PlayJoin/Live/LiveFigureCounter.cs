// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Application;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Live;

/// <summary>Counts how the game fares, and tells it four times a second while the editor shows it.</summary>
internal sealed class LiveFigureCounter(LiveTalk talk, GameApplication application)
{
    private static readonly long Pace = Stopwatch.Frequency / 4;

    private long _began, _last;
    private int _frames;
    private double _longest, _work;

    public bool IsOn
    {
        get;
        set
        {
            field = value;
            (_began, _last) = (0, 0);
        }
    }

    /// <summary>A frame begins.</summary>
    public long FrameBegan { private get; set; }

    /// <summary>A frame is over.</summary>
    public void Count()
    {
        if (!IsOn) return;
        var now = Stopwatch.GetTimestamp();
        if (_last == 0)
        {
            Begin(now);
            return;
        }
        _frames++;
        _longest = Math.Max(_longest, Milliseconds(now - _last));
        _work += Milliseconds(now - FrameBegan) - (application.Graphics?.SecondsToShow ?? 0) * 1000;
        _last = now;
        if (now - _began < Pace) return;
        Tell(Milliseconds(now - _began) / 1000, _frames, _longest, _work / _frames);
        Begin(now);
    }

    private void Tell(double seconds, int frames, double longest, double work)
    {
        Fluxion.Rhi.MemoryInfo card = default;
        application.Graphics?.Device.TryGetMemory(out card);
        var things = application.State?.WorldIfActive?.Entities.Count ?? 0;
        talk.Send(LiveWire.Figures, json =>
        {
            json.WriteNumber("fps", frames / seconds);
            json.WriteNumber("work", work);
            json.WriteNumber("longest", longest);
            json.WriteNumber("card", (long)card.TotalKib << 10);
            json.WriteNumber("free", (long)card.AvailableKib << 10);
            json.WriteNumber("memory", Environment.WorkingSet);
            json.WriteNumber("things", things);
        });
    }

    private void Begin(long now) => (_began, _last, _frames, _longest, _work) = (now, now, 0, 0, 0);

    private static double Milliseconds(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
}
