// SPDX-License-Identifier: MIT OR Apache-2.0
// Resources: loaded at once and in the background, shared by path and by id,
// handles that find nothing once let go, a loader with a half for each
// thread, failures said in words, and the loading report.
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using GameAssets = Fluxion.Core.Tests.GameAssets;

internal static partial class Program
{
    /// <summary>A resource with a half made on the loading thread and a half on the game's, counting both.</summary>
    internal sealed class Counted(string text, int madeOn)
    {
        public string Text { get; } = text;
        public int MadeOn { get; } = madeOn;
        public bool Released { get; set; }
    }

    internal sealed class CountedLoader : ResourceLoader<Counted, string>
    {
        public int Decoded;
        public int DecodedOnThread = -1;

        protected override string Decode(byte[] bytes, string path)
        {
            Interlocked.Increment(ref Decoded);
            DecodedOnThread = Environment.CurrentManagedThreadId;
            var text = System.Text.Encoding.UTF8.GetString(bytes).Trim();
            return text == "bad" ? throw new FormatException("this file says bad") : text;
        }

        protected override Counted Create(string decoded, string path) => new(decoded, Environment.CurrentManagedThreadId);

        public int PreparedOnThread = -1;

        public override void Prepare(Counted made) => PreparedOnThread = Environment.CurrentManagedThreadId;

        public override void Release(Counted resource) => resource.Released = true;
    }

    private static void ResourcesLoaded()
    {
        using var files = new GameFiles(Path.Combine(AppContext.BaseDirectory, "Project"), TestUserFolder);
        using var resources = new ResourceManager(files);

        var hero = resources.Load<TextResource>(GameAssets.Art.HeroTxt);
        Check(resources.StateOf(hero) == ResourceState.Ready && resources.Get(hero)!.Text.Trim() == "hero", "loaded at once, by its id");
        Check(resources.Load<TextResource>("res://art/hero.txt") == hero, "the same file by its path is the same resource");
        Check(resources.PathOf(hero) == "res://art/hero.txt" && resources.IdOf(hero) == GameAssets.Art.HeroTxt, "it knows its path and its id");

        var missing = resources.Load<TextResource>("res://art/gone.txt");
        Check(resources.StateOf(missing) == ResourceState.Failed && resources.Get(missing) is null, "a file that is not there fails");
        Check(resources.ErrorOf(missing)?.Contains("gone.txt") == true, "and says which: " + resources.ErrorOf(missing));

        resources.Release(hero);
        Check(resources.Get(hero) is not null, "one of two users let go: still there");
        resources.Release(hero);
        Check(resources.Get(hero) is null && resources.StateOf(hero) == ResourceState.None, "the last let go: its handle finds nothing");
        var again = resources.Load<TextResource>(GameAssets.Art.HeroTxt);
        Check(again != hero && resources.Get(hero) is null && resources.Get(again) is not null, "a slot used again is not the old handle's");
        Check(resources.Get(Handle<TextResource>.None) is null && Handle<TextResource>.None.IsNone, "none finds nothing");
        Check(Throws<InvalidOperationException>(() => resources.Load<Counted>("res://art/hero.txt")), "a type nothing loads is said at once");
    }

    private static void ResourcesInTheBackground()
    {
        using var files = new GameFiles(Path.Combine(AppContext.BaseDirectory, "Project"), TestUserFolder);
        using var resources = new ResourceManager(files);
        var loader = new CountedLoader();
        resources.AddLoader(loader);
        Check(resources.Loading.Finished && resources.Loading.Progress == 1f, "nothing loading is finished");

        var idle = resources.LoadAsync<Counted>(GameAssets.Art.HeroSprites.Idle2);
        var map = resources.LoadAsync<Counted>("res://levels/3d.txt");
        Check(resources.LoadAsync<Counted>("res://levels/3d.txt") == map, "one loading already is shared");
        Check(resources.StateOf(idle) == ResourceState.Loading && resources.Loading.Pending == 2, "two on their way");
        resources.FinishAll();
        Check(resources.Get(idle)?.Text == "idle" && resources.Get(map)?.Text == "map", "both made: " + resources.Get(idle)?.Text);
        Check(resources.Loading is { Pending: 0, Done: 2, Failed: 0, Progress: 1f }, "the report counts them done");
        Check(resources.Get(idle)!.MadeOn == Environment.CurrentManagedThreadId && loader.DecodedOnThread != Environment.CurrentManagedThreadId,
              "decoded on a loading thread, made on the game's");
        Check(loader.Decoded == 2, "each file decoded once");

        Directory.CreateDirectory(TestUserFolder);
        File.WriteAllText(Path.Combine(TestUserFolder, "bad.txt"), "bad");
        var failed = resources.LoadAsync<Counted>("user://bad.txt");
        resources.FinishAll();
        Check(resources.StateOf(failed) == ResourceState.Failed && resources.ErrorOf(failed) == "this file says bad", "a decoder's throw fails the load, saying why");
        Check(resources.Loading is { Done: 0, Failed: 1 }, "a new batch counts from nothing: " + resources.Loading);

        // More files than there are loading threads, so that some are not begun when they are asked for at once.
        var many = Enumerable.Range(0, 64).Select(number => $"user://many-{number}.txt").ToArray();
        for (var number = 0; number < many.Length; number++) File.WriteAllText(Path.Combine(TestUserFolder, $"many-{number}.txt"), $"{number}");
        var before = loader.Decoded;
        foreach (var path in many) resources.LoadAsync<Counted>(path);
        var texts = many.Reverse().Select(path => resources.Get(resources.Load<Counted>(path))?.Text).Reverse().ToArray();
        Check(texts.Select((text, number) => text == $"{number}").All(right => right), "one loading in the background, asked for at once, is there at once");
        Check(resources.Loading is { Pending: 0, Done: 64, Failed: 0 }, "and is counted done once: " + resources.Loading);
        resources.Update();
        Check(loader.Decoded == before + many.Length && resources.Loading.Done == 64, "and decoded once");

        var let = resources.LoadAsync<Counted>("res://art/hero.txt");
        resources.Release(let);
        resources.FinishAll();
        Check(resources.Get(let) is null && resources.StateOf(let) == ResourceState.None, "one let go while it loaded is never made");

        var made = resources.Get(idle)!;
        resources.Release(idle);
        Check(made.Released, "the loader gives back what it made");
        MadeInTheBackground(resources, loader);
    }

    /// <summary>What code makes on a loading thread, shared and failing as files do.</summary>
    private static void MadeInTheBackground(ResourceManager resources, CountedLoader loader)
    {
        var (makings, here) = (0, Environment.CurrentManagedThreadId);
        Counted? last = null;
        Counted Make()
        {
            Interlocked.Increment(ref makings);
            return last = new Counted("in code", Environment.CurrentManagedThreadId);
        }

        using ManualResetEventSlim begun = new(), held = new();
        var made = resources.MakeAsync("made", () =>
        {
            begun.Set();
            held.Wait();
            return Make();
        });
        Check(resources.StateOf(made) == ResourceState.Loading && resources.Get(made) is null, "what code makes in the background is not there at once");
        Check(resources.MakeAsync("made", Make) == made, "one of its name is shared");
        // One that no loading thread has begun by then would be made here.
        begun.Wait();
        held.Set();
        Check(resources.Load<Counted>("made") == made && resources.StateOf(made) == ResourceState.Ready, "and waited for where it is wanted at once");
        Check(resources.Get(made) is { Text: "in code" } there && there.MadeOn != here && makings == 1, "it is made once, on a loading thread");
        Check(loader.PreparedOnThread == last!.MadeOn, "and prepared there for its first use");

        var failed = resources.MakeAsync<Counted>("never", static () => throw new FormatException("this cannot be made"));
        resources.FinishAll();
        Check(resources.StateOf(failed) == ResourceState.Failed && resources.ErrorOf(failed) == "this cannot be made", "one that throws has failed, and says why");

        var unwanted = resources.MakeAsync("unwanted", Make);
        resources.Release(unwanted);
        resources.FinishAll();
        Check(resources.Get(unwanted) is null && (makings == 1 || last!.Released), "one let go meanwhile is given back");
    }
}
