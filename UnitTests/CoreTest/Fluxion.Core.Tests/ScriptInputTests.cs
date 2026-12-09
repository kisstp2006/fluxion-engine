// SPDX-License-Identifier: BSD-3-Clause
// What scripts hear: each event of the frame to OnInput until one takes it,
// then to OnUnhandledInput unless the interface had it; the messages a script
// hears by IHears, let go when it stops; and awaits that come back a frame
// later, stand still while the script does not run, and allocate nothing.
using Fluxion.Core.Input;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

/// <summary>Notes what it hears; takes it from the scripts after if asked to.</summary>
internal sealed class Listener(List<string> heard, string name, bool takes = false) : Script
{
    protected override void OnInput(InputEvent input)
    {
        switch (input)
        {
            case KeyEvent { Key: Key.Space, Pressed: true, Echo: false }:
                heard.Add(name + " space");
                break;
            case MouseButtonEvent { Button: MouseButton.Left, Pressed: true } click:
                heard.Add($"{name} click {click.Position.X}");
                break;
            case PadButtonEvent { Button: GamepadButton.A, Pad: 1, Pressed: true }:
                heard.Add(name + " pad A");
                break;
            default:
                return;
        }
        if (takes) input.Handled = true;
    }

    protected override void OnUnhandledInput(InputEvent input)
    {
        if (input is KeyEvent { Pressed: true } key) heard.Add($"{name} unhandled {key.Key}");
        else if (input is MouseButtonEvent { Pressed: true }) heard.Add(name + " unhandled click");
    }
}

/// <summary>Counts presses, allocating nothing.</summary>
internal sealed class PressCounter : Script
{
    public int Presses;

    protected override void OnInput(InputEvent input)
    {
        if (input is KeyEvent { Pressed: true } or MouseButtonEvent { Pressed: true }) Presses++;
    }
}

internal readonly record struct Closed(int Times);

internal sealed class Hearer : Script, IHears<Opened>, IHears<Closed>
{
    public int Opens, Closes;

    public void OnMessage(in Opened message) => Opens += message.Times;
    public void OnMessage(in Closed message) => Closes += message.Times == 0 ? throw new InvalidOperationException("closed no times") : message.Times;
}

internal sealed class Waiter : Script
{
    public int Stage, Frames;

    protected override async void OnStart()
    {
        await Wait(0.1f);
        Stage = 1;
        await NextFrame();
        Stage = 2;
        while (true)
        {
            await NextFrame();
            Frames++;
        }
    }
}

internal sealed class FailingWaiter : Script
{
    protected override async void OnStart()
    {
        await NextFrame();
        throw new InvalidOperationException("thrown after an await");
    }
}

internal static partial class Program
{
    private static void ScriptInput()
    {
        Check(ScriptDescriptions.Of(typeof(Listener)).Hooks == (ScriptHooks.Input | ScriptHooks.UnhandledInput), "the input hooks written down");
        var heard = new List<string>();
        using var world = TestWorld();
        var input = world.Input;
        world.Spawn().AddScript(new Listener(heard, "first"));
        world.Spawn().AddScript(new Listener(heard, "taker", takes: true));
        world.Spawn().AddScript(new Listener(heard, "last"));

        input.BeginFrame();
        input.Pads.ReadSlot(1, connected: true, Pads.ButtonBit(GamepadButton.A), RestingAxes);
        input.Apply(ButtonEvent(MouseButton.Left, KeyAction.Press, 10, 20));
        input.Apply(KeyEvent(Key.Space, KeyAction.Press));
        input.Apply(KeyEvent(Key.Q, KeyAction.Press));
        world.Step();
        Check(input.Events.Length == 4 && input.Events[0] is KeyEvent { Key: Key.Space } && input.Events[2] is MouseButtonEvent && input.Events[3] is PadButtonEvent,
              "the frame's events: the keys, then the pointer's, then the controllers'");
        Check(heard.SequenceEqual(["first space", "taker space", "first unhandled Q", "taker unhandled Q", "last unhandled Q",
                                   "first click 10", "taker click 10", "first pad A", "taker pad A"]),
              "each to OnInput until one takes it, then to every OnUnhandledInput: " + string.Join(", ", heard));

        heard.Clear();
        input.BeginFrame();
        input.Apply(KeyEvent(Key.Space, KeyAction.Release));
        input.Apply(KeyEvent(Key.Q, KeyAction.Release));
        input.Apply(KeyEvent(Key.W, KeyAction.Press));
        input.Apply(ButtonEvent(MouseButton.Left, KeyAction.Release, 10, 20));
        input.Apply(ButtonEvent(MouseButton.Right, KeyAction.Press, 30, 20));
        input.PointerHandled = true;
        input.KeyboardHandled = true;
        world.Step();
        Check(heard.Count == 0, "what the interface had reaches no OnUnhandledInput: " + string.Join(", ", heard));

        // A frame of the player pressing and letting go, heard by the scripts: nothing allocated.
        const int WarmUpFrames = 4, MeasuredFrames = 200;
        using var quiet = TestWorld();
        var counter = quiet.Spawn().AddScript(new PressCounter());
        var allocated = 0L;
        for (var frame = 0; frame < WarmUpFrames + MeasuredFrames; frame++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            quiet.Input.BeginFrame();
            quiet.Input.Apply(KeyEvent(Key.Space, frame % 2 == 0 ? KeyAction.Press : KeyAction.Release));
            quiet.Input.Apply(ButtonEvent(MouseButton.Left, frame % 2 == 0 ? KeyAction.Press : KeyAction.Release, 1, 1));
            quiet.Step();
            if (frame >= WarmUpFrames) allocated += GC.GetAllocatedBytesForCurrentThread() - before;
        }
        Check(allocated == 0, $"a frame of input heard by scripts allocates nothing: {allocated} bytes");
        Check(counter.Presses == (WarmUpFrames + MeasuredFrames) / 2 * 2, "and every press was heard: " + counter.Presses);
    }

    private static void ScriptMessages()
    {
        Check(ScriptDescriptions.Of(typeof(Hearer)).Hears is not null, "the generator connects what a script hears");
        using var world = TestWorld();
        var hearer = world.Spawn().AddScript(new Hearer());
        var entity = hearer.Entity;
        world.Step();
        entity.Send(new Opened(3));
        entity.Send(new Closed(2));
        world.Step();
        Check(hearer.Opens == 3 && hearer.Closes == 2, "each message type heard by its own OnMessage");
        entity.Send(new Closed(0));
        world.Step();
        Check(world.Module<Scripts>().Failures == 1 && hearer.Closes == 2, "an OnMessage that throws is reported, and the frame goes on");
        hearer.Remove();
        world.Step();
        entity.Send(new Opened(5));
        world.Step();
        Check(hearer.Opens == 3, "a script taken off hears no more");
    }

    private static void ScriptsWait()
    {
        using var world = TestWorld();
        var waiter = world.Spawn().AddScript(new Waiter());
        var steps = 0;
        while (waiter.Stage == 0 && steps < 10)
        {
            world.Step();
            steps++;
        }
        // Begun in the first frame, it counts from the second, a thirtieth at a time: a tenth is the fourth or fifth.
        Check(steps is 4 or 5, "a wait of a tenth comes back once a tenth has passed: " + steps);
        Check(waiter.Stage == 1, "and NextFrame waits for the next");
        world.Step();
        Check(waiter.Stage == 2, "which comes");
        world.Step();
        world.Step();
        Check(waiter.Frames == 2, "a loop of NextFrame goes once a frame: " + waiter.Frames);

        var entity = waiter.Entity;
        entity.Enabled = false;
        world.Step();
        world.Step();
        Check(waiter.Frames == 2, "and stands still while its entity is switched off");
        entity.Enabled = true;
        world.Step();
        Check(waiter.Frames == 3, "and goes on when it is on again");

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 100; frame++) world.Step();
        Check(GC.GetAllocatedBytesForCurrentThread() == before && waiter.Frames == 103, "an await a frame allocates nothing");

        waiter.Remove();
        world.Step();
        world.Step();
        Check(waiter.Frames == 103, "taken off, what it awaits never comes back: " + waiter.Frames);

        var failing = world.Spawn().AddScript(new FailingWaiter());
        world.Step();
        world.Step();
        var scripts = world.Module<Scripts>();
        Check(scripts.Failures == 1 && scripts.LastFailure?.Message == "thrown after an await",
              "what an async hook throws after an await is reported, not thrown on another thread");
        Check(failing.IsAttached, "and the script stays");
    }
}
