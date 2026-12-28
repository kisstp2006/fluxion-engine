// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>A renderer let go of while it is still being made is gone at once, wherever it was held: it makes nothing more, and waits only for what the driver
/// is at already. It leaves the device as it was: nothing half made stays behind.</summary>
static class ClosedWhileOpening
{
    /// <summary>The part of the time an opening takes that letting go of one may take, one just begun and one held anywhere, and how often it is tried:
    /// another program may have the computer meanwhile.</summary>
    private const double MostOfOpening = 0.1, MostAnywhere = 0.5;
    private const int Tries = 3;
    /// <summary>In how many places of an opening one is let go of; every place would take minutes.</summary>
    private const int Stops = 12;
    /// <summary>By how many frames more each time one that shares another's things is let go of later.</summary>
    private const int FramesApart = 5;
    private const long MostKeptBytes = 64 << 20;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var wasRepeatable = SceneRenderer3D.Repeatable;
        SceneRenderer3D.Repeatable = false;
        try
        {
            using var resources = new ResourceManager(files);
            // The first has made what the process and the device keep, which the second takes no time for.
            var (opening, things) = Begun(graphics, resources, path, int.MaxValue);
            opening.Renderer!.Dispose();
            var seconds = SecondsToOpen(graphics, resources, path);
            GoneAtOnce(graphics, resources, path, seconds, check);
            var alive = new Alive(graphics.Device);
            LeavesNothing(graphics, resources, path, things, seconds, alive, check);
            NextLeavesNothing(graphics, files, path, alive, check);
        }
        finally
        {
            SceneRenderer3D.Repeatable = wasRepeatable;
        }
    }

    /// <summary>The time opening one to its end takes, where each turn does as little as it can.</summary>
    private static double SecondsToOpen(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D path)
    {
        using var opening = Compiled(graphics, resources, path);
        var started = Stopwatch.GetTimestamp();
        while (!opening.Continue(TimeSpan.Zero)) { }
        var seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
        opening.Renderer!.Dispose();
        return seconds;
    }

    /// <summary>One gone on with for a turn, and then until it asked for and made so many things or is there; and how many it had. Turns would not tell where it
    /// is: it waits through many of them for what other threads make.</summary>
    internal static (RendererOpening3D Opening, int Things) Begun(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D? path, int things)
    {
        int Held() => graphics.Device.Held.List().Sum(static one => one.Count);
        var opening = Compiled(graphics, resources, path);
        using var shaders = new AskedShaders();
        var (held, before) = (0, Held());
        bool isThere;
        do
        {
            isThere = opening.Continue(TimeSpan.Zero);
            held = Math.Max(held, Held() - before);
        }
        while (!isThere && shaders.Count + held < things);
        return (opening, shaders.Count + held);
    }

    /// <summary>Counts the shaders that a renderer in the making asks for, and not those that other threads compile again and better meanwhile.</summary>
    private sealed class AskedShaders : IDisposable
    {
        public AskedShaders() => ShaderLibrary3D.Asked += Heard;
        public int Count { get; private set; }
        private void Heard(Backend backend, ShaderLibrary3D.Variant shader) => Count += WorkInTurns.IsHere ? 1 : 0;
        public void Dispose() => ShaderLibrary3D.Asked -= Heard;
    }

    /// <summary>One whose shaders are compiled, and which is yet to be begun.</summary>
    private static RendererOpening3D Compiled(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D? path)
    {
        var opening = SceneRenderer3D.Begin(graphics, resources, path);
        while (opening.IsCompiling) Thread.Sleep(1);
        return opening;
    }

    private static void GoneAtOnce(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D path, double opens, Action<bool, string> check)
    {
        var most = opens * MostOfOpening;
        var (closes, _) = Close(graphics, resources, path, things: 0, most);
        check(Limit.AtMost(closes, most), $"{path}: one closed after its first turn is gone in {closes * 1000:0.0} ms, and opening takes {opens * 1000:0.0} ms");
    }

    /// <summary>Lets go of one with so many things: the time it takes, the least of a few where that is longer than <paramref name="most"/>, and the shaders it
    /// still asks for meanwhile.</summary>
    private static (double Seconds, int Shaders) Close(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D path, int things, double most)
    {
        var (least, asked) = (double.MaxValue, 0);
        for (var attempt = 0; attempt < Tries && least > most; attempt++)
        {
            var (opening, _) = Begun(graphics, resources, path, things);
            using var shaders = new AskedShaders();
            var started = Stopwatch.GetTimestamp();
            opening.Dispose();
            least = Math.Min(least, Stopwatch.GetElapsedTime(started).TotalSeconds);
            asked += shaders.Count;
            // It may have needed fewer things than the first.
            opening.Renderer?.Dispose();
        }
        return (least, asked);
    }

    /// <summary>Let go of in one place after another, from the first thing it has to the last but one.</summary>
    private static void LeavesNothing(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D path, int things, double opens, Alive alive, Action<bool, string> check)
    {
        var (before, memory, longest, most) = (alive.Now(), GraphicsMemory.Used(), 0.0, opens * MostAnywhere);
        for (var stop = 0; stop < Stops; stop++)
        {
            var after = 1 + stop * (things - 2) / (Stops - 1);
            var (closes, asked) = Close(graphics, resources, path, after, most);
            longest = Math.Max(longest, closes);
            check(asked == 0, $"{path}: one closed with {after} of its {things} things makes nothing more: it asked for {asked} shaders");
            var now = alive.Now();
            check(now == before, $"{path}: one closed with {after} of its {things} things leaves nothing on the device: {now}, and before {before}");
        }
        var kept = GraphicsMemory.Used() - memory;
        check(Limit.AtMost(kept, MostKeptBytes), $"{path}: nor in the card's memory: {kept >> 20} MB more after {Stops} of them");
        check(Limit.AtMost(longest, most), $"{path}: and the slowest of them is gone in {longest * 1000:0.0} ms, where opening takes {opens * 1000:0.0} ms");
    }

    /// <summary>The same of each kind that shares another's things and is made a little each of its frames: the other one draws on as it did.</summary>
    private static void NextLeavesNothing(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Alive alive, Action<bool, string> check)
    {
        using var stage = Lighting.Lit(graphics, files, path, out var environment);
        stage.Camera.Get<Camera3D>().Value.Jitter = false;
        environment.Get<Environment3D>().Value.AmbientIntensity = 1000;
        stage.Place(stage.Mesh("ball", Mesh3D.Sphere(1, 32, 16)), Vector3.Zero);
        var (owner, resources) = (stage.Renderer, stage.Resources);
        var picture = Drawn(stage);
        var before = alive.Now();
        (string Whose, Func<SceneRenderer3D> Make)[] kinds =
        [
            ("a probe's", () => new SceneRenderer3D(graphics, resources, path, owner)),
            ("a mirror's", () => new SceneRenderer3D(graphics, resources, path, owner, mirrors: true)),
            ("a second eye's", () => new SceneRenderer3D(graphics, resources, path, owner, secondEye: true)),
        ];
        foreach (var (whose, make) in kinds)
        {
            var wasThere = false;
            for (var turns = 1; !wasThere; turns += FramesApart)
            {
                using (var next = new NextRenderer3D(owner, make))
                    for (var turn = 0; turn < turns && !wasThere; turn++) wasThere = next.GoOn();
                var now = alive.Now();
                check(now == before, $"{path}: {whose} let go of after {turns} frames leaves nothing on the device: {now}, and before {before}");
            }
            check(Limit.AtMost(Pictures.Differing(Drawn(stage), picture), 0), $"{path}: and the one whose things {whose} shares draws the same picture as before");
        }
    }

    /// <summary>The stage's picture with all there that it needs, whatever else is made a little at a time.</summary>
    private static byte[] Drawn(Stage stage)
    {
        SceneRenderer3D.Repeatable = true;
        try
        {
            return stage.Draw(2);
        }
        finally
        {
            SceneRenderer3D.Repeatable = false;
        }
    }

    /// <summary>What there is on a device, told as words so that a difference can be read.</summary>
    private sealed class Alive
    {
        private readonly Device _device;
        private readonly Places[] _places;

        public Alive(Device device)
        {
            _device = device;
            var shaders = new ShaderLibrary3D(device);
            _places =
            [
                new("pipelines", 256, () => shaders.CreateCompute(AnyShader).Bits, bits => device.Destroy(new Pipeline(bits))),
                Places.OfShaders(device),
                // A device has few places for them.
                new("samplers", 64, () => device.CreateSampler(new SamplerDesc()).Bits, bits => device.Destroy(new Sampler(bits))),
            ];
        }

        public string Now()
        {
            var held = _device.Held.List();
            return string.Join(", ", _places.Select(static places => $"{places.Taken()} {places.Kind}"))
                + $", {held.Sum(static one => one.Count)} textures and buffers of {held.Sum(static one => (long)one.Bytes)} bytes ({string.Join("; ", held.Select(static one => $"{one.Count} {one.Holder}"))})";
        }
    }

    private const string AnyShader = "reset";

    /// <summary>How many things of a kind there are on a device, which it does not say itself: the lower half of a handle is the thing's place, and a
    /// place given back is taken again before there is a new one.</summary>
    /// <param name="moreThanARenderers">The first time so many are made that each have the next place nobody had: no other is free then. Being more
    /// than a renderer has of them, they fill what one leaves free from then on too.</param>
    internal sealed class Places(string kind, int moreThanARenderers, Func<ulong> make, Action<ulong> letGo)
    {
        public static Places OfShaders(Device device)
        {
            var shaders = new ShaderLibrary3D(device);
            return new("shaders", 256, () => shaders.Create(AnyShader).Shader.Bits, bits => device.Destroy(new Shader(bits)));
        }

        /// <summary>How many filled every free place the first time; as many are made from then on.</summary>
        private int _enough;

        public string Kind => kind;

        public int Taken()
        {
            var made = new List<ulong>();
            var places = 0;
            for (var inARow = 0; _enough == 0 ? inARow < moreThanARenderers : made.Count < _enough;)
            {
                made.Add(make());
                var place = PlaceOf(made[^1]) + 1;
                inARow = place == places + 1 ? inARow + 1 : 0;
                places = Math.Max(places, place);
            }
            _enough = made.Count;
            made.ForEach(letGo);
            return places - made.Count;
        }

        private static int PlaceOf(ulong handle) => (int)(uint)handle;
    }
}
