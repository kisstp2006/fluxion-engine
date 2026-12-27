// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Id;
using static Fluxion.Live.Tests.Program;

namespace Fluxion.Live.Tests;

/// <summary>Files that change beside the running game, which is told of them and reads them again.</summary>
internal static class FileTests
{
    private sealed record Page(string Text);

    private sealed class Pages : ResourceLoader<Page, string>
    {
        public override bool Reloads(string part) => part.Length == 0;
        protected override string Decode(byte[] bytes, string path) => Encoding.UTF8.GetString(bytes) is var text && text != "torn" ? text : throw new FormatException("a torn page");
        protected override Page Create(string decoded, string path) => new(decoded);
    }

    public static void ReadAgain()
    {
        using var game = new Watched();
        Check(game.Live.Can("files"), "it can");
        var resources = game.Application.Resources;
        resources.AddLoader(new Pages());
        game.Write("one.page", "one");
        var page = resources.Load<Page>("res://one.page");
        resources.Add("res://two.page#made", new Page("made"));
        string Text() => resources.Get(page)!.Text;

        game.Write("one.page", "uno");
        var answer = game.ReadAgain(("res://one.page", null), ("res://two.page", null), ("res://none.page", null));
        Check(answer is { Read: ["res://one.page"], Kept: ["res://two.page"], Wrong: [], Loaded: [], Placed: [], IsGone: false } && Text() == "uno" && answer.Seconds < 5, "what became of each: " + answer);

        game.Write("one.page", "torn");
        answer = game.ReadAgain(("res://one.page", null));
        Check(answer is { Read: [], Wrong: ["res://one.page"] } && Text() == "uno", "one with a mistake leaves what was there: " + answer);

        var id = new AssetId(Uuid.Random());
        game.Write("late.page", "late");
        Check(game.ReadAgain(("res://late.page", id.ToString())) is { Read: [], Wrong: [] } && game.Application.Files.ReadText(id.ToString()) == "late", "one that came is known by its id from then on");
        File.Move(Path.Combine(game.Folder, "late.page"), Path.Combine(game.Folder, "later.page"));
        game.ReadAgain(("res://later.page", id.ToString()));
        Check(game.Application.Files.ReadText(id.ToString()) == "late", "and where it was moved to");

        game.Application.IsHeld = true;
        game.Write("one.page", "tre");
        Check(game.ReadAgain(("res://one.page", null)) is { Read.Count: 1 } && Text() == "tre", "a game that stands still reads it too");
        Check(game.ReadAgain() is { Read: [], IsGone: false }, "none at all");
        Check(game.ReadAgain(("C:/elsewhere.page", null), ("user://save.page", null)) is { Read: [], Kept: [], Wrong: [] }, "only the project's own");

        var asked = game.Live.ReadAgainAsync([("res://one.page", null)]);
        game.Leave();
        Check(asked.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult().IsGone, "a game that ends says no more");
    }

    public static void Scenes()
    {
        using var game = new Watched();
        const string Lamp = """{ "fluxion_scene": 3, "entities": [ { "uuid": "22222222-2222-4222-8222-222222222222", "name": "Lamp", "Weight": { "grams": 4 } } ] }""";
        game.Write("lamp.json", Lamp);
        game.Write("street.json", """{ "fluxion_scene": 3, "entities": [ { "uuid": "11111111-1111-4111-8111-111111111111", "name": "Street", "instance": "res://lamp.json" } ] }""");
        var street = game.Application.State!.LoadScene("res://street.json");
        Check(game.World.TryGetModule<SceneKept>(out var kept) && kept.InstanceOf(street[0].Id) is not null, "a street that is an instance of a lamp");
        game.Write("lamp.json", Lamp.Replace("4 }", "9 }"));
        var answer = game.ReadAgain(("res://lamp.json", null), ("res://street.json", null), ("res://other.json", null));
        Check(answer is { Loaded: ["res://street.json"], Placed: ["res://lamp.json"], Read: [], Kept: [], Wrong: [] }, "the scene that runs and what its things are made of: " + answer);
        Same(street[0].Get<Weight>().Value.Grams, 4, "what is there stays as it is");
        Same(game.Application.State.LoadScene("res://lamp.json")[0].Get<Weight>().Value.Grams, 9, "what is made from now on is as the file is");
    }

    /// <summary>What is not saved in the editor lies in a folder over the project's, and may be written and taken away while the game runs.</summary>
    public static void LaidOver()
    {
        var over = Directory.CreateTempSubdirectory("Fluxion laid over ").FullName;
        try
        {
            using var game = new Watched("--overlay", over);
            var resources = game.Application.Resources;
            resources.AddLoader(new Pages());
            game.Write("one.page", "saved");
            var page = resources.Load<Page>("res://one.page");
            var laid = Path.Combine(over, "one.page");
            File.WriteAllText(laid, "not saved");
            Check(game.ReadAgain(("res://one.page", null)) is { Read.Count: 1 } && resources.Get(page)!.Text == "not saved", "what is not saved is seen in the game");
            File.Delete(laid);
            Check(game.ReadAgain(("res://one.page", null)) is { Read.Count: 1 } && resources.Get(page)!.Text == "saved", "and what is saved when it was taken back");
        }
        finally { Directory.Delete(over, recursive: true); }
    }
}
