// SPDX-License-Identifier: MIT OR Apache-2.0
// Files that change while they are in use: text laid over the disk's, and
// resources read again under the handles they have, where a file that cannot
// be read any more leaves what was there.
using Fluxion.Core.Files;
using Fluxion.Core.Resources;

internal static partial class Program
{
    /// <summary>Text whose reading can be held, and whose parts are read again as the file is.</summary>
    internal sealed class HeldLoader : ResourceLoader<Counted, string>
    {
        public readonly ManualResetEventSlim MayDecode = new(true);
        public readonly List<string> Released = [];
        /// <summary>What took the place of what, with how many were let go by then.</summary>
        public readonly List<(string Now, string Before, int Released)> Exchanges = [];

        public override bool Reloads(string part) => part is "" or "loud";
        public override void Exchanged(Counted now, Counted before) => Exchanges.Add((now.Text, before.Text, Released.Count));

        protected override string Decode(byte[] bytes, string path)
        {
            var text = System.Text.Encoding.UTF8.GetString(bytes);
            MayDecode.Wait();
            return text == "bad" ? throw new FormatException("this file says bad") : path.EndsWith("#loud") ? text.ToUpperInvariant() : text;
        }

        protected override Counted Create(string decoded, string path) => new(decoded, Environment.CurrentManagedThreadId);

        public override void Release(Counted resource) => Released.Add(resource.Text);
    }

    /// <summary>Keeps files by their paths, and takes one in three frames.</summary>
    private sealed class SlowReloader(GameFiles files, string path) : IReloader
    {
        public string Text = "";
        public int Steps;

        public IEnumerable<string> Files => [path];

        public ReloadWork? Reload(string changed) => changed == path ? new Work(this) : null;

        private sealed class Work(SlowReloader owner) : ReloadWork
        {
            private string _read = "";

            public override void Read() => _read = owner.ReadIt();

            public override bool Take(long until)
            {
                if (++owner.Steps % 3 != 0) return false;
                owner.Text = _read;
                return true;
            }
        }

        private string ReadIt() => files.ReadText(path);
    }

    /// <summary>Text of which each word is another file's, kept as the same object for whoever has it.</summary>
    private sealed class Quote
    {
        public string Text = "";
        public string[] From = [];
    }

    private sealed class QuoteLoader(GameFiles files) : ResourceLoader<Quote, Quote>
    {
        public readonly List<Quote> Released = [];

        public override bool Reloads(string part) => part.Length == 0;
        public override IReadOnlyList<string> MadeOf(Quote resource) => resource.From;

        protected override Quote Decode(byte[] bytes, string path)
        {
            var from = System.Text.Encoding.UTF8.GetString(bytes).Split(' ');
            return new Quote { From = from, Text = string.Join(' ', from.Select(word => files.TryReadText(word, out var text) ? text : "?")) };
        }

        protected override Quote Create(Quote decoded, string path) => decoded;

        public override Quote Exchange(Quote made, Quote before)
        {
            (before.Text, before.From) = (made.Text, made.From);
            return before;
        }

        public override void Release(Quote resource) => Released.Add(resource);
    }

    /// <summary>What is made of other files as well is made again when one of them changes, or comes; and may stay the object it is.</summary>
    private static void MadeOfOthers()
    {
        using var files = ProjectOf("of-others", ("one.txt", "one"), ("late.txt.other", ""));
        var id = files.Assets.EnsureId("res://one.txt");
        files.WriteText("res://both.quote", $"{id} res://late.txt");
        files.WriteText("res://none.quote", "res://other.txt");
        using var resources = new ResourceManager(files);
        var loader = new QuoteLoader(files);
        resources.AddLoader(loader);
        var told = new List<string>();
        resources.Reloaded += told.AddRange;
        var (both, none) = (resources.Get(resources.Load<Quote>("res://both.quote"))!, resources.Get(resources.Load<Quote>("res://none.quote"))!);
        Check(both.Text == "one ?" && none.Text == "?", "one file is there and one is not: " + both.Text);
        void Change(string path, string text)
        {
            told.Clear();
            files.WriteText(path, text);
            resources.Reload([path]);
            resources.FinishAll();
        }
        Change("res://one.txt", "uno");
        Check(both.Text == "uno ?" && told.SequenceEqual(["res://both.quote"]), $"a file one is made of by its id: {both.Text}; {string.Join(", ", told)}");
        Change("res://late.txt", "due");
        Check(both.Text == "uno due" && ReferenceEquals(resources.Get(resources.Load<Quote>("res://both.quote")), both), "one that comes later, by its path, and the object is the same: " + both.Text);
        Check(loader.Released.Count == 2 && !loader.Released.Contains(both) && none.Text == "?", "the new one is let go of in its place");
        Change("res://both.quote", "res://late.txt");
        Change("res://one.txt", "tre");
        Check(both.Text == "due" && told.Count == 0, "no longer made of it, it is left alone");
    }

    /// <summary>Thousands of files change at once, as where another branch is checked out, and the game goes through what it holds once.</summary>
    private static void ManyReadAgain()
    {
        const int Held = 4000, Others = 16000;
        const double MostMilliseconds = 100;
        using var files = ProjectOf("many");
        // Several at once: whatever looks through new files on a computer takes most of the time.
        void WriteAll(string text) => Parallel.For(0, Held, each => File.WriteAllText(Path.Combine(files.ProjectRoot, $"level{each}.level"), text));
        WriteAll("old");
        using var resources = new ResourceManager(files);
        var loader = new HeldLoader();
        resources.AddLoader(loader);
        var held = Enumerable.Range(0, Held).Select(each => resources.Load<Counted>($"res://level{each}.level")).ToArray();
        string[] changed = [.. Enumerable.Range(0, Held).Select(each => $"res://level{each}.level"), .. Enumerable.Range(0, Others).Select(each => $"res://other{each}.level")];
        var quickest = TimeSpan.MaxValue;
        // Up to three times, as another program may take the processor in one of them.
        foreach (var text in (string[])["new", "newer", "newest"])
        {
            WriteAll(text);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var outcome = resources.Reload(changed);
            var asked = watch.Elapsed;
            if (asked < quickest) quickest = asked;
            resources.FinishAll();
            Console.WriteLine($"{changed.Length} files that changed at once, {Held} of them held: asked for in {asked.TotalMilliseconds:F1} ms, read in {watch.Elapsed.TotalMilliseconds:F0} ms");
            Check(outcome.IsDone && outcome.Read.Count == Held && held.All(each => resources.Get(each)!.Text == text), "all that is held is read again, however many files changed");
            if (quickest.TotalMilliseconds < MostMilliseconds) break;
        }
        Check(quickest.TotalMilliseconds < MostMilliseconds, $"and looked for in one go: {quickest.TotalMilliseconds:F1} ms");
    }

    /// <summary>What another found out about files that came and were moved is taken without looking at all of them.</summary>
    private static void AssetsFollowed()
    {
        using var files = ProjectOf("followed", ("art/one.txt", "one"), ("art/two.txt", "two"));
        var assets = files.Assets;
        var (one, two) = (assets.EnsureId("res://art/one.txt"), assets.EnsureId("res://art/two.txt"));
        string Whole(string path) => Path.Combine(files.ProjectRoot, path);
        Directory.CreateDirectory(Whole("old"));
        File.Move(Whole("art/one.txt"), Whole("old/one.txt"));
        File.WriteAllText(Whole("art/three.txt"), "three");
        var three = new AssetId(Fluxion.Id.Uuid.Random());
        assets.Follow([(one, "old/one.txt"), (three, "art/three.txt")]);
        Check(assets.PathOf(one) == "res://old/one.txt" && files.ReadText(three.ToString()) == "three", "one that was moved is found where it is, and one that came by its id");
        File.Copy(Whole("art/two.txt"), Whole("art/copy.txt"));
        assets.Follow([(two, "art/copy.txt")]);
        Check(assets.PathOf(two) == "res://art/two.txt", "a copy with the same id does not take its place");
        File.Delete(Whole("art/two.txt"));
        File.Move(Whole("art/copy.txt"), Whole("art/two.txt"));
        var other = new AssetId(Fluxion.Id.Uuid.Random());
        assets.Follow([(other, "art/two.txt")]);
        Check(assets.PathOf(other) == "res://art/two.txt" && assets.PathOf(two) is null, "another file of the same name is another asset");
        // Told of at once, in the one order and in the other.
        for (var turn = 1; turn <= 2; turn++)
        {
            var (moved, name) = (assets.EnsureId("res://art/two.txt"), $"moved{turn}.txt");
            File.Move(Whole("art/two.txt"), Whole("old/" + name));
            File.WriteAllText(Whole("art/two.txt"), "a new one");
            (AssetId, string)[] both = [(moved, "old/" + name), (new AssetId(Fluxion.Id.Uuid.Random()), "art/two.txt")];
            assets.Follow(turn == 1 ? both : [both[1], both[0]]);
            Check(!moved.IsNone && assets.PathOf(moved) == "res://old/" + name && assets.PathOf(both[1].Item1) == "res://art/two.txt", $"a file that was moved, and another where it was: {assets.PathOf(moved)}");
        }
    }

    /// <summary>What many read at once is read once, for as long as one of them has it, and tried again where it could not be.</summary>
    private static void ReadOnceForAll()
    {
        var reads = 0;
        var fails = false;
        var shared = new SharedReads<string, Counted>(key =>
        {
            Interlocked.Increment(ref reads);
            Thread.Sleep(10);
            return fails ? throw new IOException("not now") : new Counted(key, 0);
        });
        var got = new Counted[16];
        Parallel.For(0, got.Length, at => got[at] = shared.Of("one"));
        Check(reads == 1 && got.All(each => ReferenceEquals(each, got[0])), $"read once by {got.Length} at once: {reads}");
        GC.Collect();
        Check(ReferenceEquals(shared.Of("one"), got[0]) && reads == 1, "and kept while one has it");
        shared.Forget(key => key == "one");
        Check(!ReferenceEquals(shared.Of("one"), got[0]) && reads == 2, "read again once it is forgotten");
        fails = true;
        Check(Throws<IOException>(() => shared.Of("two")), "one that cannot be read says so");
        fails = false;
        Check(shared.Of("two").Text == "two" && reads == 4, "and is tried again by the next");
        GC.KeepAlive(got);
    }

    private static void FilesLaidOver()
    {
        using var files = ProjectOf("laid", ("art/one.txt", "on the disk"));
        var id = files.Assets.EnsureId("res://art/one.txt");
        files.Lay("res://art/one.txt", "not saved"u8.ToArray());
        Check(files.ReadText("res://art/one.txt") == "not saved" && files.ReadText(id.ToString()) == "not saved" && files.IsLaid("res://art/one.txt") && files.IsLaid(id.ToString()), "what is laid over a file is read before it, by its path and its id");
        files.Lay(id.ToString(), "still not"u8.ToArray());
        Check(files.ReadText("res://art/one.txt") == "still not", "laid by its id");
        files.WriteText("res://art/one.txt", "saved");
        Check(files.ReadText("res://art/one.txt") == "still not" && File.ReadAllText(Path.Combine(files.ProjectRoot, "art/one.txt")) == "saved", "writing goes to the disk");
        files.Lay("res://art/one.txt", null);
        Check(files.ReadText("res://art/one.txt") == "saved" && !files.IsLaid("res://art/one.txt"), "and taken away the disk's is read");
        files.Lay("res://art/one.txt.import", "{}"u8.ToArray());
        Check(files.Exists("res://art/one.txt.import") && files.TryReadText("res://art/one.txt.import", out _) && !File.Exists(Path.Combine(files.ProjectRoot, "art/one.txt.import")), "a file that is not there yet");
        files.Lay("res://art/one.txt.import", null);
        Check(!files.Exists("res://art/one.txt.import"), "and is gone with it");
        Check(Throws<ArgumentException>(() => files.Lay("user://save.txt", [])), "only the project's");
    }

    private static void ResourcesReadAgain()
    {
        using var files = ProjectOf("again", ("one.level", "one"), ("two.level", "two"), ("base.preset", """{ "tile_size": 8 }"""), ("two.level.import", ""));
        var preset = files.Assets.EnsureId("res://base.preset");
        files.WriteText("res://two.level.import", $$"""{ "base": "{{preset}}" }""");
        using var resources = new ResourceManager(files);
        var loader = new HeldLoader();
        resources.AddLoader(loader);
        var told = new List<string>();
        resources.Reloaded += told.AddRange;
        var (one, two) = (resources.Load<Counted>("res://one.level"), resources.Load<Counted>("res://two.level"));
        var loud = resources.Add("res://one.level#loud", new Counted("ONE", 0));
        var made = resources.Add("res://one.level#made", new Counted("made", 0));
        string TextOf(Handle<Counted> handle) => resources.Get(handle)!.Text;

        Check(resources.Holds("res://one.level") && resources.Holds("res://two.level.import") && !resources.Holds("res://one.lev") && !resources.Holds("res://base.preset"), "it knows of which files it holds something");
        files.WriteText("res://one.level", "uno");
        loader.MayDecode.Reset();
        var outcome = resources.Reload(["res://one.level", "res://nobody.level"]);
        resources.Update();
        Check(!outcome.IsDone && resources.IsReloading && TextOf(one) == "one" && resources.Loading.Finished, "what was there stays while it is read, and no loading screen counts it");
        loader.MayDecode.Set();
        resources.FinishAll();
        Check(TextOf(one) == "uno" && TextOf(loud) == "UNO" && TextOf(made) == "made" && TextOf(two) == "two", "exchanged under its handles, the parts its loader reads again too");
        Check(resources.Get(one)!.MadeOn == Environment.CurrentManagedThreadId && loader.Released.Order(StringComparer.Ordinal).SequenceEqual(["ONE", "one"]), "made on the game's thread, and the old let go");
        Check(told.SequenceEqual(["res://one.level"]) && !resources.IsReloading, "told once: " + string.Join(", ", told));
        Check(outcome is { IsDone: true, Read: ["res://one.level"], Kept: [], Wrong: [] }, "whoever asked knows of it, and nothing of a file that nobody holds");
        Check(loader.Exchanges.SequenceEqual([("uno", "one", 0), ("UNO", "ONE", 1)]) || loader.Exchanges.SequenceEqual([("UNO", "ONE", 0), ("uno", "one", 1)]), "its loader is told of both while both are there: " + string.Join(", ", loader.Exchanges));
        outcome = resources.Reload([]);
        Check(outcome.IsDone, "and nothing is waited for where there is nothing to read");
        var once = resources.Add("res://once.level#made", new Counted("made", 0));
        outcome = resources.Reload(["res://once.level"]);
        Check(outcome is { IsDone: true, Read: [], Kept: ["res://once.level"], Wrong: [] } && TextOf(once) == "made", "what is made only once is kept, and told of at once");

        files.WriteText("res://one.level", "bad");
        told.Clear();
        var said = WarningsOf(() =>
        {
            outcome = resources.Reload(["res://one.level"]);
            resources.FinishAll();
        });
        Check(outcome is { IsDone: true, Read: [], Kept: [], Wrong: ["res://one.level"] }, "one with a mistake is told as wrong");
        Check(TextOf(one) == "uno" && resources.StateOf(one) == ResourceState.Ready && told.Count == 0 && said is [var fault] && fault.Contains("this file says bad"), "a broken file leaves the old, and is told of once however much is made of it: " + string.Join("; ", said));
        File.Delete(Path.Combine(files.ProjectRoot, "one.level"));
        WarningsOf(() =>
        {
            resources.Reload(["res://one.level"]);
            resources.FinishAll();
        });
        Check(TextOf(one) == "uno", "and so does one that is gone");

        // One that failed at first is there once its file is mended.
        files.WriteText("res://late.level", "bad");
        var late = resources.Load<Counted>("res://late.level");
        files.WriteText("res://late.level", "late");
        resources.Reload(["res://late.level"]);
        resources.FinishAll();
        Check(resources.StateOf(late) == ResourceState.Ready && TextOf(late) == "late" && resources.ErrorOf(late) is null, "one that failed at first");

        // The last of many wins, whichever is read first.
        for (var number = 0; number < 200; number++)
        {
            files.Lay("res://two.level", System.Text.Encoding.UTF8.GetBytes($"{number}"));
            resources.Reload(["res://two.level"]);
            if (number % 7 == 0) resources.Update();
        }
        resources.FinishAll();
        Check(TextOf(two) == "199", "the last of many: " + TextOf(two));

        // A preset that changed reads again what goes on from it.
        files.Lay("res://two.level", "with it"u8.ToArray());
        told.Clear();
        outcome = resources.Reload([preset.ToString()]);
        Check(!outcome.IsDone, "what goes on from a preset is looked for first");
        resources.FinishAll();
        Check(outcome is { IsDone: true, Read: ["res://two.level"] }, "and then told of");
        Check(TextOf(two) == "with it" && told.SequenceEqual(["res://two.level"]), "what goes on from a preset: " + string.Join(", ", told));
        files.Lay("res://base.preset", "{ \"tile_size\": 9"u8.ToArray());
        var ofPreset = WarningsOf(() =>
        {
            resources.Reload([preset.ToString()]);
            resources.FinishAll();
        });
        Check(ofPreset.Count == 1 && ofPreset[0].Contains("base.preset"), "a preset with a mistake in it is told of: " + string.Join("; ", ofPreset));
        files.Lay("res://base.preset", null);
        files.Lay("res://two.level", "its own"u8.ToArray());
        resources.Reload(["res://two.level.import"]);
        resources.FinishAll();
        Check(TextOf(two) == "its own", "and how it is brought in is its own");

        // Read again while it is first read, or let go meanwhile.
        loader.MayDecode.Reset();
        var early = resources.LoadAsync<Counted>("res://base.preset");
        files.Lay("res://base.preset", "newer"u8.ToArray());
        resources.Reload(["res://two.level"]);
        resources.Release(two);
        loader.MayDecode.Set();
        resources.FinishAll();
        Check(resources.Get(two) is null && resources.StateOf(early) == ResourceState.Ready, "one let go meanwhile is not made again");

        var slow = new SlowReloader(files, "res://slow.txt");
        resources.AddReloader(slow);
        files.Lay("res://slow.txt", "in steps"u8.ToArray());
        resources.Reload(["res://slow.txt"]);
        for (var frame = 0; frame < 2000 && resources.IsReloading; frame++)
        {
            Check(slow.Text == (slow.Steps < 3 ? "" : "in steps"), "taken over some frames");
            resources.Update();
            Thread.Sleep(1);
        }
        Check(slow is { Text: "in steps", Steps: 3 }, $"and then all of it, in {slow.Steps} steps");
    }
}
