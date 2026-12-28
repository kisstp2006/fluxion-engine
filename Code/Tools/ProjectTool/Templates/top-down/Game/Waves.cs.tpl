using System.ComponentModel;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Sends the critters, one wave after the other, and tells when one of them is taken apart. It is the place to change how a round goes: each line of
/// its list is a wave.</summary>
public sealed class Waves : Script, IStartsAgain
{
    /// <summary>A wave begins.</summary>
    [Message] public readonly record struct Begun(int Number);
    /// <summary>A critter has fallen apart. Way is where the last shot flew.</summary>
    [Message] public readonly record struct Popped(Vector2 Place, Vector2 Way, int Points, Color Tin);

    /// <summary>What comes in one wave, and how.</summary>
    public struct Wave
    {
        /// <summary>How many quick small ones.</summary>
        public int Mice;
        /// <summary>How many that spit from afar.</summary>
        public int Toads;
        /// <summary>How many slow strong ones.</summary>
        public int Tortoises;
        /// <summary>How long it is from one to the next.</summary>
        [Unit("s"), Range(0.05, 20)] public float Between;
        /// <summary>Out of how many hatches they come.</summary>
        [Range(1, 10)] public int Hatches;
    }

    /// <summary>The waves in turn. The last one comes again and again, each time larger.</summary>
    public Wave[] List = [new() { Mice = 5, Between = 1, Hatches = 1 }];
    /// <summary>How much larger the last wave gets each time.</summary>
    [Range(0, 3)] public float Grows = 0.25f;
    /// <summary>How long it is quiet before a wave.</summary>
    [Unit("s"), Range(0, 30)] public float Quiet = 2.4f;
    /// <summary>No more critters than this are in the garden at once.</summary>
    [Range(1, 200)] public int MostAtOnce = 26;
    /// <summary>A hatch nearer to the machine than this stays shut.</summary>
    [Unit("tiles"), Range(0, 30)] public float NotNearerThan = 6;

    /// <summary>The scenes of the three kinds.</summary>
    [Category("Critters"), AssetFilter(".json")] public AssetId Mouse, Toad, Tortoise;

    private readonly List<AssetId> _coming = [];
    private Machine _machine = null!;
    private Arena _arena = null!;
    private Hatch[] _hatches = [];
    private int _hatchCount, _next;
    private float _wait, _between;

    /// <summary>Which wave it is, from 1; 0 before the first.</summary>
    public int Number { get; private set; }
    /// <summary>How many critters are in the garden or in a hatch that has begun to rattle.</summary>
    public int Alive { get; private set; }

    protected override void OnStart()
    {
        (_machine, _arena) = (this.Need<Machine>(), this.Need<Arena>());
        _hatches = [.. World.AllScripts<Hatch>()];
        StartAgain();
    }

    public void StartAgain()
    {
        Entity[] critters = [.. Entity.Children];
        foreach (var critter in critters) critter.Despawn();
        _coming.Clear();
        (Number, Alive, _wait) = (0, 0, Quiet);
    }

    protected override void OnFixedUpdate(float delta)
    {
        _wait -= delta;
        if (_wait > 0) return;
        if (_coming.Count > 0) SendNext();
        else if (Alive == 0) Begin(Number + 1);
    }

    private void Begin(int number)
    {
        Number = number;
        var wave = List[Math.Min(number, List.Length) - 1];
        var larger = 1 + Grows * Math.Max(number - List.Length, 0);
        void Add(AssetId critter, int count) => _coming.AddRange(Enumerable.Repeat(critter, (int)MathF.Round(count * larger)));
        Add(Mouse, wave.Mice);
        Add(Toad, wave.Toads);
        Add(Tortoise, wave.Tortoises);
        (_between, _hatchCount) = (wave.Between / larger, Math.Max(wave.Hatches, 1));
        Send(new Begun(number));
    }

    /// <summary>One of those that are still to come goes to one of the hatches that the machine is far enough from.</summary>
    private void SendNext()
    {
        if (Alive >= MostAtOnce) return;
        _wait = _between;
        var critter = _coming[Randomness.Int(0, _coming.Count)];
        _coming.Remove(critter);
        var far = _hatches.Where(hatch => Vector2.Distance(hatch.Place, _machine.Place) > NotNearerThan * _arena.TileSize).ToArray();
        if (far.Length == 0) far = _hatches;
        // Each wave begins at another hatch.
        far[(Number + _next++ % _hatchCount) % far.Length].Expect(critter);
        Alive++;
    }

    /// <summary>Puts a critter into the garden: what a hatch calls once it is open.</summary>
    public void LetOut(AssetId scene, Vector2 place)
    {
        var critter = Application.State!.Spawn(scene.ToString(), Entity);
        critter.Get<Transform2D>().Value.Position = place;
        var kind = critter.GetScript<Critter>()!;
        critter.Connect((Entity _, in Life.Ended ended) =>
        {
            if (--Alive == 0 && _coming.Count == 0) _wait = Quiet;
            Send(new Popped(ended.Place, ended.Way, kind.Points, kind.Tin));
            critter.Despawn();
        });
    }
}
