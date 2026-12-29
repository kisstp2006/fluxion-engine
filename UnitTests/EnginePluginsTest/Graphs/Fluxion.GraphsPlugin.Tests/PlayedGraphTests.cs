// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Graph.Compiler;
using Fluxion.Platform;
using Fluxion.Play;

namespace Fluxion.GraphsPlugin.Tests;

/// <summary>This program played as a game from an editor, in a process of its own: its graph is followed, has the game stand still, and is let go on.</summary>
internal static class PlayedGraphTests
{
    private const string Channel = "fluxion.graphs", Main = "main.scene.json";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>Whether this program was started as that game, and has run as it.</summary>
    public static bool IsGame(string[] args)
    {
        if (!args.Contains("--supervised")) return false;
        using var application = new GameApplication(GameApplicationOptions.FromArguments(args, new() { Backend = Backend.None }));
        application.Run();
        return true;
    }

    public static async Task Run(Action<bool, string> check)
    {
        var scene = AssetId.Parse("b3b0c6a2-6f0e-4a57-9e52-2f1b3d1c7a10");
        using var project = new GraphProject($$""" "application": { "main_scene": "{{scene}}" }, "plugins": { "enabled": ["Graphs"] } """);
        var graph = project.Add("door.fxgraph", GraphWatchTests.Door);
        File.WriteAllText(project.PathOf(Main), $$"""
            { "fluxion_scene": 3, "entities": [ { "uuid": "11111111-1111-4111-8111-111111111111", "name": "Café door",
              "scripts": [ { "type": "Fluxion.Plugins.Scripting.GraphScript", "graph": "{{graph}}" } ] } ] }
            """);
        File.WriteAllText(project.PathOf(Main + ".uid"), scene.ToString());

        var (said, heard) = (new List<string>(), new List<JsonElement>());
        var unsaved = Directory.CreateDirectory(project.PathOf(".unsaved")).FullName;
        using var play = new PlaySession(new PlayOptions { ProjectFolder = project.Folder, OverlayFolder = unsaved, Program = typeof(PlayedGraphTests).Assembly.Location, Arguments = ["--user", project.PathOf(".user")] });
        play.Said += line => { lock (said) said.Add(line.Text); };
        play.Live.On(Channel, message => { lock (heard) heard.Add(message.Clone()); });
        JsonElement? Last(string kind)
        {
            lock (heard) return heard.FindLast(message => message.TryGetProperty(kind, out _)) is { ValueKind: JsonValueKind.Object } found ? found.GetProperty(kind) : null;
        }
        async Task<JsonElement> Came(string kind, Func<JsonElement, bool> fits, string what)
        {
            for (var waited = 0; waited < Patience.TotalMilliseconds; waited += 10)
            {
                if (Last(kind) is { } last && fits(last)) return last;
                await Task.Delay(10);
            }
            lock (said) throw new TimeoutException($"{what} never came: {Last(kind)}\n{string.Join('\n', said)}");
        }
        void Tell(string member, string value) => play.Live.Send(Channel, json =>
        {
            json.WritePropertyName(member);
            json.WriteRawValue(value);
        });

        play.Start();
        check(await play.Live.Joined.WaitAsync(Patience), "a played game joins");
        Tell("watch", $$"""{ "graph": "{{graph}}" }""");
        var things = await Came("things", list => list.GetArrayLength() == 1, "the thing that has the graph");
        check(things[0].GetProperty("name").GetString() == "Café door", "the thing of the scene is told: " + things);
        await Came("ran", ran => ran.GetProperty("function").GetString() == "OnUpdate", "what runs");

        // Its values are changed and put back from outside, as the fields of a class are.
        var id = things[0].GetProperty("id").GetUInt64();
        async Task Becomes(string path, string? value, string was, string now)
        {
            var answer = await play.Live.SetAsync(id, path, value).WaitAsync(Patience);
            check(answer is { Wrong: null } && answer.Was == was && answer.Now == now, $"{path}: {answer}");
        }
        await Becomes("scripts/0/how wide", "3.25", "1.5", "3.25");
        await Becomes("scripts/0/how wide", null, "3.25", "1.5");
        await Becomes("scripts/Fluxion.Plugins.Scripting.GraphScript/On~1off", "false", "true", "false");
        check(await play.Live.SetAsync(id, "scripts/0/how deep", "1").WaitAsync(Patience) is { Wrong: not null }, "one that it does not have is no value of it");

        string Stops(params uint[] nodes) => "[" + string.Join(", ", nodes.Select(node => $$"""{ "graph": "{{graph}}", "function": "OnUpdate", "node": {{node}} }""")) + "]";
        Tell("stops", Stops(10));
        var held = await Came("held", _ => true, "that it stands still");
        var swings = int.Parse(held.GetProperty("variables").GetProperty("swings").GetString()!);
        check(held.GetProperty("node").GetUInt32() == 10, "it stands still at its node: " + held);
        for (var waited = 0; !play.Live.State.IsHeld && waited < 200; waited++) await Task.Delay(10);
        check(play.Live.State.IsHeld, "and says that it is held");
        await Task.Delay(300);
        Tell("go", "\"next\"");
        held = await Came("held", now => now.GetProperty("node").GetUInt32() == 11, "the next node");
        check(held.GetProperty("variables").GetProperty("swings").GetString() == swings.ToString(), "it stood still all the while: " + held);
        Tell("stops", Stops());
        Tell("go", "\"on\"");
        await Came("ran", ran => ran.GetProperty("values").EnumerateArray().Any(value => value[0].GetUInt32() == 11 && int.Parse(value[3].GetString()!) > swings + 5), "that it runs on");

        // An editor lays a graph over the project that is not saved yet, and tells the game so.
        async Task<LiveFiles> Changed(string from, string to)
        {
            File.WriteAllText(Path.Combine(unsaved, "door.fxgraph"), GraphWatchTests.Door.Replace(from, to));
            return await play.Live.ReadAgainAsync([("res://door.fxgraph", graph.ToString())]).WaitAsync(Patience);
        }
        const int Leap = 100_000;
        var taken = await Changed("""{ "b": 1 }""", $$"""{ "b": {{Leap}} }""");
        check(taken.Read.SequenceEqual(["res://door.fxgraph"]), $"a graph that is not saved yet reaches the running game: {string.Join(", ", taken.Wrong)}");
        bool Leapt(JsonElement ran) => ran.GetProperty("values").EnumerateArray().Any(value => value[0].GetUInt32() == 11 && int.Parse(value[3].GetString()!) > Leap);
        await Came("ran", Leapt, "that it runs on in the newer code");
        taken = await Changed("""{ "id": 11, "kind": "var.set", "member": "swings" }""", """{ "id": 11, "kind": "var.set", "member": "gone" }""");
        check(taken.Wrong.SequenceEqual(["res://door.fxgraph"]) && taken.Read.Count == 0, "one with a problem is not taken");
        var atLine = 1 + GraphWatchTests.Door.AsSpan(0, GraphWatchTests.Door.IndexOf("""{ "id": 11,""", StringComparison.Ordinal)).Count('\n');
        bool IsSaid()
        {
            lock (said) return said.Exists(line => line.StartsWith($"res://door.fxgraph:{atLine}, node 11: ", StringComparison.Ordinal));
        }
        for (var waited = 0; !IsSaid() && waited < 200; waited++) await Task.Delay(10);
        lock (said) check(IsSaid(), "which is said at its node: " + string.Join('\n', said));

        // It stands still again as the editor that played it stops it.
        Tell("stops", Stops(10));
        await Task.Delay(300);
        var end = await play.StopAsync().WaitAsync(Patience);
        check(end == new PlayEnd(PlayOutcome.Stopped, 0), $"one that stands still ends when it is to: {end}");
        lock (said) check(!said.Exists(line => line.Contains("rror")), "and nothing went wrong: " + string.Join('\n', said));
    }

    /// <summary>What an editor gives a graph's variable in the running game counts from the next frame on.</summary>
    public static async Task GivenFromOutside(Action<bool, string> check)
    {
        var (scene, house) = (AssetId.Parse("b3b0c6a2-6f0e-4a57-9e52-2f1b3d1c7a11"), AssetId.Parse("b3b0c6a2-6f0e-4a57-9e52-2f1b3d1c7a12"));
        using var project = new GraphProject($$""" "application": { "main_scene": "{{scene}}" }, "plugins": { "enabled": ["Graphs"] } """);
        var file = new GraphFile { Name = "runner" };
        file.Variables.Add(new Variable { Name = "speed", Type = "int", Default = 1, Exported = true });
        file.Variables.Add(new Variable { Name = "way", Type = "int", Exported = true });
        file.Variables.Add(new Variable { Name = "said", Type = "ReflectStr", Default = "hello", Exported = true });
        file.Variables.Add(new Variable { Name = "notes", Type = "NumberList", Exported = true });
        file.Variables.Add(new Variable { Name = "friend", Type = "fx_scripting_handle", Exported = true });
        file.Variables.Add(new Variable { Name = "ever", Type = "int", Default = 1, Exported = true });
        file.Variables.Add(new Variable { Name = "wide", Type = "int", Default = 1, Exported = true });
        var update = GraphGame.Hook(file, "OnUpdate", out var entry);
        update.Link(entry, "then", GraphGame.Add(update, "way", GraphGame.Node(update, "var.get", "speed"), "value", null), "in");
        var runner = project.Add("runner.fxgraph", file.Write());
        // The thing stands inside a house, which the scene has an instance of.
        File.WriteAllText(project.PathOf("house.scene"), $$"""
            { "fluxion_scene": 3, "entities": [ { "uuid": "11111111-1111-4111-8111-111111111114", "name": "House" },
              { "uuid": "11111111-1111-4111-8111-111111111112", "name": "Runner", "parent": "11111111-1111-4111-8111-111111111114",
                "scripts": [ { "type": "Fluxion.Plugins.Scripting.GraphScript", "graph": "{{runner}}", "wide": 4, "said": "from the house", "notes": [ 1, 2 ] } ] },
              { "uuid": "11111111-1111-4111-8111-111111111113", "name": "Friend", "parent": "11111111-1111-4111-8111-111111111114" } ] }
            """);
        File.WriteAllText(project.PathOf("house.scene.uid"), house.ToString());
        File.WriteAllText(project.PathOf(Main), $$"""{ "fluxion_scene": 3, "entities": [ { "uuid": "11111111-1111-4111-8111-111111111115", "name": "Home", "instance": "{{house}}" } ] }""");
        File.WriteAllText(project.PathOf(Main + ".uid"), scene.ToString());
        using var play = new PlaySession(new PlayOptions { ProjectFolder = project.Folder, Program = typeof(PlayedGraphTests).Assembly.Location, Arguments = ["--user", project.PathOf(".user")] });
        var said = new System.Collections.Concurrent.ConcurrentQueue<string>();
        play.Said += line => said.Enqueue(line.Text);
        play.Start();
        check(await play.Live.Joined.WaitAsync(Patience), "a game joins");
        // A thing inside an instance has another UUID in the world than in the file: it is found as a person does.
        async Task<LiveRow> The(string name)
        {
            var found = new TaskCompletionSource<LiveRow>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Look(LiveFound came)
            {
                if (came.Rows.FirstOrDefault(row => row.Name == name) is { } row) found.TrySetResult(row);
            }
            play.Live.FoundCame += Look;
            play.Live.Find(name, [], 5);
            var thing = await found.Task.WaitAsync(Patience);
            play.Live.FoundCame -= Look;
            return thing;
        }
        var (thing, friend) = ((await The("Runner")).Id, (await The("Friend")).Uuid);
        var where = await play.Live.WhereAsync(thing).WaitAsync(Patience);
        check(where.Rows is [{ Name: "Home", InstanceOf: not null }, { Name: "Runner" }], $"it is in the house: {string.Join(", ", where.Rows)}; {string.Join('\n', said)}");
        Task<LiveAnswer> Give(string variable, string? json) => play.Live.SetAsync(thing, "scripts/0/" + variable, json).WaitAsync(Patience);
        // How far it went since it was asked last.
        async Task<int> Went()
        {
            await Give("way", "0");
            for (var waited = 0; waited < Patience.TotalMilliseconds; waited += 10)
                if (await Give("way", "0") is { Was: { } way } && way != "0") return int.Parse(way);
                else await Task.Delay(10);
            return 0;
        }

        const int Fast = 100_000;
        var slow = await Went();
        var given = await Give("speed", Fast.ToString());
        check(given == new LiveAnswer("1", Fast.ToString()), $"a variable that is as the graph has it is there to be changed: {given}");
        var fast = await Went();
        check(slow is > 0 and < Fast && fast >= Fast && fast % Fast == 0, $"and the thing goes faster from the next frame on: {slow}, {fast}");
        given = await Give("speed", null);
        check(given == new LiveAnswer(Fast.ToString(), "1") && await Went() is > 0 and < Fast, $"until it has the graph's own value again: {given}");

        // A text, a list and a thing: each is changed, and put back to what the graph has, whatever the house gave it.
        async Task Becomes(string variable, string? json, string was, string now)
        {
            given = await Give(variable, json);
            var (wasNow, isNow) = (JsonNode.Parse(given.Was ?? "null"), JsonNode.Parse(given.Now ?? "null"));
            check(given.Wrong is null && JsonNode.DeepEquals(wasNow, JsonNode.Parse(was)) && JsonNode.DeepEquals(isNow, JsonNode.Parse(now)), $"{variable}: {given}");
        }
        await Becomes("said", "\"jó napot\"", "\"from the house\"", "\"jó napot\"");
        await Becomes("said", null, "\"jó napot\"", "\"hello\"");
        await Becomes("notes", "[ 5, 6, 7 ]", "[ 1, 2 ]", "[ 5, 6, 7 ]");
        await Becomes("notes", null, "[ 5, 6, 7 ]", "[]");
        await Becomes("friend", $"\"{friend}\"", "null", $"\"{friend}\"");
        await Becomes("friend", null, $"\"{friend}\"", "null");

        // The graph has other start values: a thing has them where nobody gave it one, or where that was taken back, and not where a hand did, though it gave the very same.
        await Give("ever", "1");
        await Becomes("wide", null, "4", "1");
        foreach (var variable in file.Variables)
            if (variable.Type == "int") variable.Default = 2;
        File.WriteAllText(project.PathOf("runner.fxgraph"), file.Write());
        var taken = await play.Live.ReadAgainAsync([("res://runner.fxgraph", runner.ToString())]).WaitAsync(Patience);
        check(taken.Read.Count == 1, $"the graph is read again: {string.Join(", ", taken.Wrong)}");
        await Becomes("speed", "3", "2", "3");
        await Becomes("ever", "3", "1", "3");
        await Becomes("wide", "3", "2", "3");
        check(await play.StopAsync().WaitAsync(Patience) == new PlayEnd(PlayOutcome.Stopped, 0), "and it ends");
    }
}
