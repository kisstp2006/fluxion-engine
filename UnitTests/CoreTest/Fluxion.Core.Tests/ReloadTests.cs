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

        public override bool Reloads(string part) => part is "" or "loud";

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

    private static void FilesLaidOver()
    {
        using var files = ProjectOf("laid", ("art/one.txt", "on the disk"));
        var id = files.Assets.EnsureId("res://art/one.txt");
        files.Lay("res://art/one.txt", "not saved"u8.ToArray());
        Check(files.ReadText("res://art/one.txt") == "not saved" && files.ReadText(id.ToString()) == "not saved", "what is laid over a file is read before it, by its path and its id");
        files.Lay(id.ToString(), "still not"u8.ToArray());
        Check(files.ReadText("res://art/one.txt") == "still not", "laid by its id");
        files.WriteText("res://art/one.txt", "saved");
        Check(files.ReadText("res://art/one.txt") == "still not" && File.ReadAllText(Path.Combine(files.ProjectRoot, "art/one.txt")) == "saved", "writing goes to the disk");
        files.Lay("res://art/one.txt", null);
        Check(files.ReadText("res://art/one.txt") == "saved", "and taken away the disk's is read");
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

        files.WriteText("res://one.level", "uno");
        loader.MayDecode.Reset();
        resources.Reload(["res://one.level", "res://nobody.level"]);
        resources.Update();
        Check(resources.IsReloading && TextOf(one) == "one" && resources.Loading.Finished, "what was there stays while it is read, and no loading screen counts it");
        loader.MayDecode.Set();
        resources.FinishAll();
        Check(TextOf(one) == "uno" && TextOf(loud) == "UNO" && TextOf(made) == "made" && TextOf(two) == "two", "exchanged under its handles, the parts its loader reads again too");
        Check(resources.Get(one)!.MadeOn == Environment.CurrentManagedThreadId && loader.Released.Order(StringComparer.Ordinal).SequenceEqual(["ONE", "one"]), "made on the game's thread, and the old let go");
        Check(told.SequenceEqual(["res://one.level"]) && !resources.IsReloading, "told once: " + string.Join(", ", told));

        files.WriteText("res://one.level", "bad");
        told.Clear();
        var said = WarningsOf(() =>
        {
            resources.Reload(["res://one.level"]);
            resources.FinishAll();
        });
        Check(TextOf(one) == "uno" && resources.StateOf(one) == ResourceState.Ready && told.Count == 0 && said.Count == 2 && said[0].Contains("this file says bad"), "a broken file leaves the old: " + string.Join("; ", said));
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
        resources.Reload([preset.ToString()]);
        resources.FinishAll();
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
