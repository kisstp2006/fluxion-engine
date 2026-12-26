// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Threading;

internal static partial class Program
{
    /// <summary>Work done a time at a go goes on where it was held, never beside the one that asks for it, and says its faults.</summary>
    private static void WorkGoesInTurns()
    {
        const int Pieces = 20;
        var (done, atWork, together) = (0, false, false);
        void Work()
        {
            for (; done < Pieces; done++)
            {
                atWork = true;
                Thread.Yield();
                atWork = false;
                WorkInTurns.MayPause();
            }
        }
        using (var work = new WorkInTurns(Work))
        {
            Check(!work.Finished && done == 0, "work in turns begins as it is first gone on with");
            var turns = 1;
            for (; !work.Continue(TimeSpan.Zero); turns++)
            {
                together |= atWork;
                Check(done == turns - 1 && !work.Finished, "with no time it does one piece a turn");
            }
            Check(work.Finished && done == Pieces && turns == Pieces + 1 && !together, $"and never while the other thread is at work: {done} in {turns} turns");
            Check(work.Continue(TimeSpan.Zero), "once done it stays so");
        }
        done = 0;
        using (var work = new WorkInTurns(Work)) Check(work.Continue(Timeout.InfiniteTimeSpan) && done == Pieces, "with no end of time it is done in one go");
        done = 0;
        using (var work = new WorkInTurns(Work)) work.Continue(TimeSpan.Zero);
        Check(done == Pieces, "work let go of half-way is done to its end");
        done = 0;
        using (new WorkInTurns(Work)) { }
        Check(done == 0, "work never begun is not done");

        var waiting = true;
        using (var work = new WorkInTurns(() => { while (waiting && WorkInTurns.Pause()) { } }))
        {
            Check(!work.Continue(TimeSpan.FromDays(1)), "work that waits for others gives its turn back at once");
            waiting = false;
            Check(work.Continue(TimeSpan.Zero), "and goes on once they are done");
        }
        var beside = new TaskCompletionSource();
        using (var work = new WorkInTurns(() => WorkInTurns.Await(beside.Task)))
        {
            Check(!work.Continue(TimeSpan.FromSeconds(1)) && !work.Continue(TimeSpan.FromSeconds(1)), "what waits for a task gives its turn away");
            beside.SetResult();
            Check(work.Continue(TimeSpan.FromSeconds(1)), "and goes on once the task is done");
        }
        WorkInTurns.Await(Task.Run(static () => Thread.Sleep(1)));
        using (var work = new WorkInTurns(() => { WorkInTurns.MayPause(); throw new InvalidDataException("no such picture"); }))
        {
            Check(!work.Continue(TimeSpan.Zero), "a fault comes when it comes");
            for (var ask = 0; ask < 2; ask++)
            {
                var said = "";
                try
                {
                    work.Continue(TimeSpan.Zero);
                }
                catch (InvalidDataException fault)
                {
                    said = fault.Message;
                }
                Check(said == "no such picture" && work.Finished, "and is thrown to who goes on with it, however often");
            }
        }
        Check(!WorkInTurns.Pause(), "elsewhere there is nobody to give a turn to");
        WorkInTurns.MayPause();
    }
}
