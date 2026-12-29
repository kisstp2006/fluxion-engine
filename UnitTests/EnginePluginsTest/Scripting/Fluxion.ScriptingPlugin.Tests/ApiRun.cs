// SPDX-License-Identifier: MIT OR Apache-2.0
// What a graph is told of a game's own code, and may do with it: its scripts as classes, their fields read and set
// and their methods called; functions that take time, with what they give in the end or what went wrong; how
// functions are shown, and the names they had.
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json.Nodes;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Plugins.Scripting;
using Fluxion.Scripting;

internal static unsafe class ApiRun
{
    private const float FrameSeconds = 1f / 60;
    private const int MostFrames = 600;
    /// <summary>How long a frame lets the tasks of other threads have.</summary>
    private const int BetweenFrames = 1;

    private const string Source = """
        using System.Collections.Generic;
        using System.ComponentModel;
        using System.Threading.Tasks;
        using Fluxion.Core.Assets;
        using Fluxion.Core.Messages;
        using Fluxion.Core.Resources;
        using Fluxion.Core.Scripting;
        using Fluxion.Core.World;
        using Fluxion.Ecs;

        namespace Shed;

        public enum Mood { Calm, Angry }
        public struct Wear { public int Hits; public float Rust; }

        [GraphNode("Has knocked", Icon = "hand"), FormerName("Shed.Knock"), Message] public readonly record struct Knocked(int Times);

        [GraphNode("Paint", "Looks"), FormerName("Colour"), Component] public struct Paint
        {
            [FormerName("Thick")] public float Thickness = 1;
            [Result] public int Coats;
            [Browsable(false)] public int Drips;
            public Handle<TextResource> Label;
            public Paint() { }
        }

        [GraphNode(group: "Doors", Icon = "doorOpen"), FormerName("Shed.OldDoor")]
        public class Door : Script
        {
            public bool Loud = true;
            /// <summary>How strong it is.</summary>
            [GraphNode("Strength", Words = "power"), FormerName("Power")] public float Strength = 2;
            public Mood Mood;
            public Wear Wear = new() { Hits = 3 };
            public Entity Key;
            public Component<Paint> Paint;
            public string Sign { get; set; } = "shut";
            [Result] public int Opened;
            [ReadOnly(true)] public int Number = 7;
            public List<int> Steps = [];
            [AssetFilter("wav", "ogg")] public AssetId Creak;
            public Handle<TextResource> Note;

            protected override void OnStart() => Entity.Connect((Entity _, in Knocked knocked) => Opened += knocked.Times);

            /// <summary>Opens it.</summary>
            [Connectable, GraphNode("Open the door", IsCommon = true), FormerName("Unlock")]
            public int Open(float speed = 1, string who = "nobody")
            {
                Sign = $"open to {who}";
                Strength *= speed;
                return ++Opened;
            }

            [Connectable] public async Task<string> Ask([GraphNode("What is asked")] string question, [AssetFilter("wav")] AssetId sound = default)
            {
                await Wait(0.1f);
                return question + (sound.IsNone ? "!" : "?");
            }

            [Connectable] public async Task Break()
            {
                await NextFrame();
                throw new System.InvalidOperationException("it is broken");
            }

            [Connectable] public ScriptWait Rest() => Wait(0.1f);
            [Connectable] public List<int> Walk() => Steps;
        }

        public sealed class HeavyDoor : Door { public int Weight = 40; }
        public class Holder<T> : Script { public int Count; }
        public sealed class UsesHolder : Script { public int Count = new Holder<int>().Count; }

        [ScriptApi, GraphNode(group: "Handles"), FormerName("Knobs")]
        public static class Handles
        {
            [FormerName("Twist")] public static async Task<int> Turn(int by)
            {
                await Task.Delay(20);
                return by * 2;
            }

            public static async ValueTask<string> Word()
            {
                await Task.Run(() => { });
                return System.Environment.CurrentManagedThreadId.ToString();
            }

            public static Task<Entity> Ready(Entity door) => Task.FromResult(door);
            public static Task Fail() => Task.FromException(new System.InvalidOperationException("no handle"));
            [FormerName("Size")] public static float Width { get; set; } = 3;
            public static Task<List<int>> Numbers() => Task.FromResult(new List<int>());
        }

        public static class Make
        {
            public static Script Door(Entity entity) => entity.AddScript(new Door());
            public static Script Heavy(Entity entity) => entity.AddScript(new HeavyDoor());
            public static void Paint(Entity entity) => entity.Add(new Paint());
        }
        """;

    /// <summary>A caller that waits for what it called, as a graph does.</summary>
    private sealed class Waiting : ITimedCaller
    {
        private ulong _last;
        public bool IsCalling;
        public ulong Ended;
        public string? Failure;
        public byte[] Result = [];
        public int Size;
        public int Thread;

        public ulong Later() => IsCalling ? ++_last : 0;

        public void Finish(ulong number, void* result)
        {
            (Ended, Failure, Thread) = (number, null, Environment.CurrentManagedThreadId);
            Result = result is null ? [] : new ReadOnlySpan<byte>(result, Size).ToArray();
            if (Size == sizeof(ApiText)) Result = Encoding.UTF8.GetBytes(((ApiText*)result)->ToString());
        }

        public void Fail(ulong number, string message) => (Ended, Failure) = (number, message);
    }

    private sealed class Heard(List<string> said) : LogWriter
    {
        public override void Write(in LogEntry entry) => said.Add(entry.Text);
    }

    public static void Run(Action<bool, string> check)
    {
        using var scripting = new ScriptingHost();
        using var world = new GameWorld(new FrameTime(FrameSeconds));
        scripting.CSharp.Attach(world);
        var project = Path.GetFullPath("Shed/Shed.csproj");
        check(scripting.Host.Load(project, Game.CompileSource("Shed", Source), out var module) == ScriptingStatus.Ok, "a game whose code a graph may call loads");
        object? Made(string name, Entity entity) => scripting.CSharp.CodeOf(module)!.Assembly.GetType("Shed.Make")!.GetMethod(name)!.Invoke(null, [entity]);
        IsDescribed(check, JsonNode.Parse(scripting.Engine.Describe())!);

        var api = scripting.Api;
        var door = world.Spawn();
        door.Name = "door";
        var script = (Script)Made("Door", door)!;
        var plain = world.Spawn();
        var mainThread = Environment.CurrentManagedThreadId;

        // Calls are made while the world steps, as a graph's are.
        void During(Action act)
        {
            var isDone = false;
            var probe = new Probe(() =>
            {
                if (isDone) return;
                isDone = true;
                act();
            });
            world.AddSystem(probe);
            world.Step();
            world.RemoveSystem(probe);
            check(isDone, "what a step was to do was done");
        }
        ScriptingStatus Call(string name, void** args, void* result) =>
            api.Function(name) is var function && function != FluxionScripting.None ? api.Call(function, args, result) : throw new Exception($"no function {name}");
        string Error() => FluxionScripting.TakeError()?.Message ?? "";

        During(() =>
        {
            var handle = door.Id.Value;
            void** args = stackalloc void*[] { &handle, null, null };
            float strength;
            check(Call("Shed.Door.get_Strength", args, &strength) == ScriptingStatus.Ok && strength == 2, $"a script's field is read: {strength}");
            strength = 5;
            args[1] = &strength;
            check(Call("Shed.Door.set_Strength", args, null) == ScriptingStatus.Ok && Game.Read<float>(script, "Strength") == 5, "and set");
            var mood = 1;
            args[1] = &mood;
            check(Call("Shed.Door.set_Mood", args, null) == ScriptingStatus.Ok && Game.Read<object>(script, "Mood")!.ToString() == "Angry", "an enum is set");
            (int Hits, float Rust) wear;
            check(Call("Shed.Door.get_Wear", args, &wear) == ScriptingStatus.Ok && wear.Hits == 3, "a struct of the game's is read");
            var key = plain.Id.Value;
            args[1] = &key;
            check(Call("Shed.Door.set_Key", args, null) == ScriptingStatus.Ok && Game.Read<Entity>(script, "Key") == plain, "an entity is set by its handle");
            ulong found = 0;
            check(Call("Shed.Door.get_Key", args, &found) == ScriptingStatus.Ok && found == plain.Id.Value, "and given by it");
            ApiText sign;
            check(Call("Shed.Door.get_Sign", args, &sign) == ScriptingStatus.Ok && sign.ToString() == "shut", "a text is read");
            fixed (byte* letters = "locked"u8)
            {
                var text = new ApiText(letters, 6);
                args[1] = &text;
                check(Call("Shed.Door.set_Sign", args, null) == ScriptingStatus.Ok && SignOf(script) == "locked", "and set, in a property");
            }
            float speed = 2;
            var opened = 0;
            fixed (byte* letters = "Anna"u8)
            {
                var who = new ApiText(letters, 4);
                args[1] = &speed;
                args[2] = &who;
                check(Call("Shed.Door.Open", args, &opened) == ScriptingStatus.Ok && opened == 1 && SignOf(script) == "open to Anna" && Game.Read<float>(script, "Strength") == 10,
                      "a script's method is called with what it takes, and gives what it gives");
            }
            handle = plain.Id.Value;
            check(Call("Shed.Door.get_Strength", args, &strength) == ScriptingStatus.Raised && Error() is var missing && missing.Contains("has no Shed.Door"), $"a thing without the script says so");
        });

        During(() =>
        {
            var heavy = (Script)Made("Heavy", plain)!;
            var handle = plain.Id.Value;
            float strength;
            void** args = stackalloc void*[] { &handle };
            check(Call("Shed.Door.get_Strength", args, &strength) == ScriptingStatus.Ok && strength == Game.Read<float>(heavy, "Strength"), "a script that derives from one is one");
        });

        const int Knocks = 5;
        var opened = Game.Read<int>(script, "Opened");
        During(() =>
        {
            var (handle, times) = (door.Id.Value, Knocks);
            void** args = stackalloc void*[] { &handle, &times };
            check(Call("Knocked.send", args, null) == ScriptingStatus.Ok, "a message is sent to one thing");
        });
        check(Game.Read<int>(script, "Opened") == opened + Knocks, "which hears it with what it holds");

        TakesTime(check, scripting, During, Call, door, world, mainThread);
        IsRenamed(check, world, Made);
        IsReloaded(check, scripting, module, During, Call, door);
        CostsNothing(check, During, Call, door);
    }

    private static string? SignOf(Script door) => door.GetType().GetProperty("Sign")!.GetValue(door) as string;

    private delegate ScriptingStatus Caller(string name, void** args, void* result);

    private static JsonNode Named(JsonNode list, string name) => list.AsArray().Single(one => (string?)one!["name"] == name)!;

    private static void IsDescribed(Action<bool, string> check, JsonNode api)
    {
        var door = Named(api["classes"]!, "Shed.Door");
        string Text(JsonNode? node) => node?.ToJsonString().Replace("\"", "'") ?? "nothing";
        check((bool?)door["script"] == true && Text(door["former"]) == "['Shed.OldDoor']", "a script is a class that says it is one, with the name it had");
        var open = Named(door["methods"]!, "Open");
        check(Text(open["node"]) == "{'title':'Open the door','group':'Doors','icon':'doorOpen','common':true}" && Text(open["former"]) == "['Unlock']" && (string?)open["result"] == "int" && (string?)open["doc"] == "Opens it." && (string?)open["params"]![1]!["default"] == "nobody",
              $"its method says how it is shown, the group and the icon from its script: {Text(open["node"])}");
        check((int)Named(door["methods"]!, "get_Strength")["flags"]! == 1 && (string?)Named(door["methods"]!, "set_Strength")["params"]![0]!["type"] == "float", "a field is read by a function without effect, and set by another");
        var fields = door["fields"]!;
        var strength = Named(fields, "Strength");
        check(Text(strength["node"]) == "{'title':'Strength','group':'Doors','icon':'doorOpen','words':'power'}" && (string?)strength["doc"] == "How strong it is.", "and says how it is shown");
        check((bool?)door["of_things"] == true && (bool?)Named(api["classes"]!, "Timer")["of_things"] == true && (bool?)Named(api["classes"]!, "Entity")["of_things"] == true && Named(api["classes"]!, "InputAction")["of_things"] is null,
              "which classes are of things is said");
        var names = string.Join(" ", fields.AsArray().Select(field => (string?)field!["name"]));
        check(names == "Loud Strength Mood Wear Key Paint Sign Opened Number Creak Note", $"its fields are those a graph can hold: {names}");
        check((string?)Named(fields, "Mood")["type"] == "Mood" && Named(fields, "Mood")["read_only"] is null && Text(Named(fields, "Opened")["read_only"]) == "true" && Text(Named(fields, "Number")["read_only"]) == "true",
              "what the code works out by itself is not set");
        check(Text(Named(fields, "Strength")["former"]) == "['Power']" && (string?)Named(fields, "Creak")["type"] == "AssetId" && Text(Named(fields, "Creak")["endings"]) == "['wav','ogg']"
              && Text(Named(fields, "Note")["kind"]) == "'Fluxion.Core.Resources.TextResource'" && Text(Named(fields, "Paint")["read_only"]) == "true", "a former name, the files an asset may be, and what a handle is of");
        check(door["methods"]!.AsArray().All(method => (string?)method!["name"] is not ("set_Opened" or "set_Number" or "set_Paint" or "get_Steps")), "and nothing sets those");
        var types = api["types"]!;
        check(Named(types, "Wear")["fields"]!.AsArray().Count == 2 && Named(types, "Mood")["members"]!.AsArray().Count == 2, "the types its fields hold are described");

        var ask = Named(door["methods"]!, "Ask");
        check((int)ask["flags"]! == 2 && (string?)ask["result"] == "ReflectStr" && Text(ask["params"]![1]!["endings"]) == "['wav']" && Text(ask["node"]!["sockets"]) == "{'question':'What is asked'}", "a method that takes time says so, and what it gives in the end");
        check((int)Named(door["methods"]!, "Break")["flags"]! == 2 && Named(door["methods"]!, "Break")["result"] is null && (int)Named(door["methods"]!, "Rest")["flags"]! == 2, "one that gives nothing, and a wait");
        check(Named(door["methods"]!, "Walk")["result"] is null && Named(door["methods"]!, "Walk")["flags"] is null, "one that gives what no graph holds is called, and gives nothing");

        var turn = Named(api["functions"]!, "Handles.Turn");
        check((int)turn["flags"]! == 2 && (string?)turn["result"] == "int" && Text(turn["former"]) == "['Handles.Twist','Knobs.Turn','Knobs.Twist']" && Text(turn["node"]) == "{'group':'Handles'}", $"a function by every name it had: {Text(turn["former"])}");
        check(Text(Named(api["functions"]!, "Handles.SetWidth")["former"]) == "['Handles.SetSize','Knobs.SetWidth','Knobs.SetSize']", "and what sets a property");
        check(!api["functions"]!.AsArray().Any(function => (string?)function!["name"] == "Handles.Numbers"), "a task of what no graph holds is left out");
        var paint = Named(api["components"]!, "Paint");
        check(Text(paint["node"]) == "{'title':'Paint','group':'Looks'}" && Text(paint["former"]) == "['Colour']", "a component");
        var knocked = Named(api["events"]!, "Knocked");
        check(Text(knocked["node"]) == "{'title':'Has knocked','icon':'hand'}" && Text(knocked["former"]) == "['Shed.Knock']" && (string?)knocked["send"] == "Knocked.send" && Named(api["functions"]!, "Knocked.send")["params"]!.AsArray().Count == 2, "a message, and what sends it to one thing");
        var paintFields = Named(types, "Paint")["fields"]!;
        check(Text(Named(paintFields, "Thickness")["former"]) == "['Thick']" && Text(Named(paintFields, "Coats")["read_only"]) == "true" && Text(Named(paintFields, "Label")["kind"]) == "'Fluxion.Core.Resources.TextResource'"
              && Named(paintFields, "Thickness")["read_only"] is null && (bool?)Named(paintFields, "Drips")["hidden"] == true, "a component's fields");
        check(!api["classes"]!.AsArray().Any(owner => ((string?)owner!["name"])!.Contains("Holder<") || ((string?)owner["name"])!.EndsWith("GraphScript")), "neither a closed generic script nor a graph is a class");
        check((string?)Named(api["functions"]!, "InputActions.Find")["result_kind"] == "InputAction" && (string?)Named(api["functions"]!, "Texts.Read")["params"]![0]!["kind"] == "Fluxion.Core.Resources.TextResource",
              "an engine's function says what a handle is of");
    }

    /// <summary>What takes time gives its result later, on the game's thread, to who waits for it, or what went wrong.</summary>
    private static void TakesTime(Action<bool, string> check, ScriptingHost scripting, Action<Action> during, Caller call, Entity door, GameWorld world, int mainThread)
    {
        var waiting = new Waiting();
        TimedCalls.Add(waiting);
        try
        {
            void Until(ulong number, string what)
            {
                var frames = 0;
                for (; waiting.Ended != number && frames < MostFrames; frames++)
                {
                    Thread.Sleep(BetweenFrames);
                    world.Step();
                }
                check(waiting.Ended == number, what);
            }

            waiting.IsCalling = true;
            waiting.Size = sizeof(int);
            during(() =>
            {
                var by = 21;
                var early = -1;
                void** args = stackalloc void*[] { &by };
                check(call("Handles.Turn", args, &early) == ScriptingStatus.Ok && early == -1 && waiting.Ended == 0, "a function that takes time comes back at once, with nothing yet");
            });
            Until(1, "and is done later");
            check(waiting.Failure is null && BitConverter.ToInt32(waiting.Result) == 42 && waiting.Thread == mainThread, "with what it gives, on the game's thread");

            waiting.Size = sizeof(ApiText);
            during(() => call("Handles.Word", null, null));
            Until(2, "a value task ends too");
            check(Encoding.UTF8.GetString(waiting.Result) == mainThread.ToString(), "what follows an await in it is on the game's thread");

            during(() =>
            {
                var handle = door.Id.Value;
                ulong given = 0;
                void** args = stackalloc void*[] { &handle };
                check(call("Handles.Ready", args, &given) == ScriptingStatus.Ok && given == door.Id.Value && waiting.Ended == 2, "one that is done at once gives its result at once");
                check(call("Handles.Fail", null, null) == ScriptingStatus.Raised && FluxionScripting.TakeError()!.Value.Message == "no handle", "and one that failed at once fails there");
            });

            waiting.Size = sizeof(ApiText);
            during(() =>
            {
                var handle = door.Id.Value;
                fixed (byte* letters = "who"u8)
                {
                    var question = new ApiText(letters, 3);
                    var sound = default(Fluxion.Core.Assets.AssetId);
                    void** args = stackalloc void*[] { &handle, &question, &sound };
                    call("Shed.Door.Ask", args, null);
                }
            });
            Until(3, "a script's method that waits is done");
            check(Encoding.UTF8.GetString(waiting.Result) == "who!", "with its text");

            void OnDoor(string method) => during(() =>
            {
                var handle = door.Id.Value;
                void** args = stackalloc void*[] { &handle };
                check(call(method, args, null) == ScriptingStatus.Ok, $"{method} begins");
            });
            OnDoor("Shed.Door.Break");
            Until(4, "one that throws later ends");
            check(waiting.Failure == "it is broken", $"with what it threw: {waiting.Failure}");
            OnDoor("Shed.Door.Rest");
            Until(5, "a wait of a script's is waited out");

            // Nobody waits: a scene's connection does not.
            waiting.IsCalling = false;
            var said = new List<string>();
            var log = new Heard(said);
            Log.AddWriter(log);
            try
            {
                OnDoor("Shed.Door.Break");
                for (var frame = 0; frame < 5; frame++) world.Step();
            }
            finally
            {
                Log.RemoveWriter(log);
            }
            check(waiting.Ended == 5 && said.Exists(line => line.Contains("it is broken")), "what is thrown where nobody waits is logged");
        }
        finally
        {
            TimedCalls.Remove(waiting);
        }
    }

    /// <summary>A scene that names a method, a script and a message as they were called before.</summary>
    private static void IsRenamed(Action<bool, string> check, GameWorld world, Func<string, Entity, object?> made)
    {
        world.AddSystem(new FrameTimers());
        var bell = Scene.Load(world, Encoding.UTF8.GetBytes("""
            { "fluxion_scene": 3, "entities": [ { "name": "bell", "scripts": [ { "type": "Shed.OldDoor", "Power": 4 } ], "Timer": { "wait_time": 0.01, "autostart": true },
              "connections": [ { "on": "Timer.Timeout", "call": "Shed.OldDoor.Unlock", "with": { "speed": 3 } } ] } ] }
            """))[0];
        for (var frame = 0; frame < 4; frame++) world.Step();
        check(Game.Read<float>(bell.Scripts[0], "Strength") >= 12 && Game.Read<int>(bell.Scripts[0], "Opened") > 0, $"a connection finds a method by the name it had: {Game.Read<float>(bell.Scripts[0], "Strength")}");
    }

    /// <summary>The code loaded again: its fields are the newer code's, and one that is gone is not described any more.</summary>
    private static void IsReloaded(Action<bool, string> check, ScriptingHost scripting, ulong module, Action<Action> during, Caller call, Entity door)
    {
        check(scripting.Host.Reload(module, Game.CompileSource("Shed", Source.Replace("public float Strength = 2;", "public double Strength = 2;").Replace("public bool Loud = true;", "public bool Quiet;"))) == ScriptingStatus.Ok, "newer code loads");
        var newer = Named(JsonNode.Parse(scripting.Engine.Describe())!["classes"]!, "Shed.Door");
        var names = string.Join(" ", newer["fields"]!.AsArray().Select(field => (string?)field!["name"]));
        check(names.StartsWith("Quiet Strength Mood") && !newer["methods"]!.AsArray().Any(method => (string?)method!["name"] is "get_Loud" or "set_Loud"), $"a field that is gone is not described, and one that came is: {names}");
        during(() =>
        {
            var handle = door.Id.Value;
            double strength = 0;
            void** args = stackalloc void*[] { &handle };
            check(call("Shed.Door.get_Strength", args, &strength) == ScriptingStatus.Ok && strength > 0, $"a field of another type is read as it is now: {strength}");
        });
    }

    /// <summary>Reading and setting a script's fields and calling its method makes no garbage.</summary>
    private static void CostsNothing(Action<bool, string> check, Action<Action> during, Caller call, Entity door)
    {
        during(() =>
        {
            const int Times = 1000;
            var handle = door.Id.Value;
            double strength = 0;
            ulong key = 0;
            (int, float) wear;
            void** args = stackalloc void*[] { &handle, null };
            long before = 0;
            // The first half warms up.
            for (var time = 0; time < 2 * Times; time++)
            {
                if (time == Times) before = GC.GetAllocatedBytesForCurrentThread();
                args[1] = null;
                call("Shed.Door.get_Strength", args, &strength);
                call("Shed.Door.get_Key", args, &key);
                call("Shed.Door.get_Paint", args, &key);
                call("Shed.Door.get_Wear", args, &wear);
                args[1] = &wear;
                call("Shed.Door.set_Wear", args, null);
                key = 0;
                args[1] = &key;
                call("Shed.Door.set_Key", args, null);
            }
            var made = GC.GetAllocatedBytesForCurrentThread() - before;
            check(made == 0, $"fields are read and set without garbage: {made} bytes in {Times} turns");
        });
    }
}
