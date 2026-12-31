// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>Where the light changed of late, for the probes there to follow it faster than their hysteresis lets them:
/// round what moved, came or went in the distance field, round a light that changed (everywhere for a sun) or what glows, and
/// everywhere when the sky did. Each light has a box of its own, and so have the field, what glows and the sky. What changed just now
/// every probe in its box follows; what goes on changing, a flashlight in a shaking hand or a fan, only those whose own
/// rays, sent the same way twice, tell that it reaches them (gi-probe-blend.fxs), so that the others keep their light
/// still.</summary>
internal sealed class ProbeStir3D
{
    /// <summary>What the probes round a change keep of their last light while it changes, eased back to the hysteresis
    /// elsewhere over so many frames after it stops; and what a probe lit again after it missed a turn keeps.</summary>
    public const float Hysteresis = 0.85f;
    public const int Frames = 30;
    /// <summary>What they keep of it as what glows is switched: most of a room's light is what its walls hand round, which would
    /// linger long after the glow that it was of.</summary>
    private const float SwitchedHysteresis = 0.7f;
    /// <summary>The frames after a change before they are eased back: a room's walls hand the light round for so long.</summary>
    private const int Settling = 60;
    /// <summary>Over how many times as many turns as the hysteresis has it a probe's light is the mean once it has settled, and the most of its last
    /// light it keeps then.</summary>
    private const float SettledTimes = 16, MostKept = 0.999f;
    /// <summary>What share of the brightest that suns and sky were of late is so little that what the probes kept of it would shine on, being many times
    /// as bright as what comes after it and handed on from wall to wall; and what share of that brightest is left after a frame.</summary>
    private const float Dark = 0.35f, BrightestLeft = 0.995f;
    /// <summary>What every probe keeps of its last light then; for how many turns of it, and over how many more it is eased back.</summary>
    private const float DarkenedHysteresis = 0.5f;
    private const int DarkenedTurns = 40, DarkenedEasing = 20;
    /// <summary>The frames without a change after which one that went on is taken to have ended.</summary>
    private const int StillFrames = 3;
    /// <summary>How far past what moved its probes are stirred, as much as it is large, and at least, in metres.</summary>
    private const float Reach = 1, LeastReach = 2;
    /// <summary>How far round what glows otherwise its probes are stirred, in metres: about as far as it lights a room.</summary>
    private const float GlowReach = 10;
    private const float Everywhere = 1e18f;
    /// <summary>The boxes the shaders are given: more changes than that at once share them.</summary>
    private const int MostBoxes = 4;

    /// <summary>A box of the world, low above high for none.</summary>
    internal struct Box()
    {
        public Vector3 Low = new(float.MaxValue), High = new(float.MinValue);

        public Box(Vector3 low, Vector3 high) : this() => (Low, High) = (low, high);

        public readonly bool IsNone => Low.X > High.X;
        public readonly float Across => IsNone ? 0 : (High - Low).Length();
        public readonly Box With(in Box other) => new(Vector3.Min(Low, other.Low), Vector3.Max(High, other.High));

        public readonly bool HoldsMiddleOf(in Box other)
        {
            var middle = (other.Low + other.High) / 2;
            return middle.X >= Low.X && middle.Y >= Low.Y && middle.Z >= Low.Z && middle.X <= High.X && middle.Y <= High.Y && middle.Z <= High.Z;
        }
    }

    /// <summary>One thing that changes the light: where it did over the last frames, for how long it has gone on, and how
    /// long ago it last did.</summary>
    private sealed class Change(float beginning = Hysteresis)
    {
        private Box _lately = new(), _before = new();
        private int _gathered, _lasted;
        private int _ago = Settling + Frames + 1;

        public bool IsOver => _ago > Settling + Frames;
        public Box Where => _lately.With(_before);

        public void Happens(in Box box)
        {
            if (box.IsNone) return;
            // Somewhere it did not reach before: something new, whatever else went on.
            if (IsOver || !Where.HoldsMiddleOf(box)) _lasted = 0;
            _lately = _lately.With(box);
            _ago = 0;
        }

        /// <summary>A frame ends: the places it changed longest ago are let go of.</summary>
        public void Pass()
        {
            if (IsOver) return;
            _ago++;
            _lasted++;
            if (++_gathered < Frames && !IsOver) return;
            (_before, _lately, _gathered) = (IsOver ? new Box() : _lately, new Box(), 0);
        }

        /// <summary>What the probes there keep of their last light, against <paramref name="hysteresis"/> elsewhere.</summary>
        public float Keep(float hysteresis) => MathF.Min(_lasted < Frames ? beginning : float.Lerp(Hysteresis, hysteresis, MathF.Max(_ago - Settling, 0) / (float)Frames), hysteresis);

        /// <summary>How surely every probe there is to follow it, whatever its rays tell: wholly as it begins and once it has
        /// ended, less and less while it goes on.</summary>
        public float Sure => _ago >= StillFrames ? 1 : Math.Clamp(2 - _lasted / (float)Frames, 0, 1);
    }

    private sealed class Light
    {
        public readonly Change Change = new();
        /// <summary>Where it stands and all its settings but how bright it is.</summary>
        public int Print;
        /// <summary>How bright it is, and how bright it was when anything last shone.</summary>
        public Vector3 Bright, Shone;
        public Box Where;
        public uint Seen;
    }

    private readonly Dictionary<EntityId, Light> _lights = [];
    private readonly List<EntityId> _gone = [];
    private readonly Change _field = new(), _glow = new(SwitchedHysteresis), _sky = new();
    private readonly (Box Where, float Keep, float Sure)[] _boxes = new (Box, float, float)[MostBoxes];
    private int _boxCount;
    private uint _frame;
    private int _skyPrint, _surfaces, _quietFrames;
    private float _brightest;
    /// <summary>The turns since the world went dark, and since the lamps near the eye did.</summary>
    private float _darkFor = float.MaxValue, _lampsDarkFor = float.MaxValue;
    private readonly Dimming3D _dimming = new();
    private Vector3 _ambient;
    private bool _hadSky, _glowed;
    /// <summary>The frames in which every probe that is lit still begins anew.</summary>
    private int _beginning;

    /// <summary>Whether the light the probes keep is other in this frame, whatever turn they take.</summary>
    public bool IsDimmed => _dimming.Times != 1;

    private float DarkFor => MathF.Min(_darkFor, _lampsDarkFor);

    /// <param name="framesATurn">In how many frames every probe is lit once.</param>
    /// <param name="surfaces">Another number once a material or a mesh is another: what the probes' rays meet looks otherwise, wherever it is.</param>
    /// <param name="isTurn">Whether probes are lit this frame: how long ago something changed is counted in such frames.</param>
    public void Update(GameWorld world, DistanceFields3D fields, Vector3 eye, int framesATurn, int surfaces, bool isTurn)
    {
        _frame++;
        if (isTurn)
        {
            _field.Pass();
            _glow.Pass();
            _sky.Pass();
            foreach (var light in _lights.Values) light.Change.Pass();
        }
        var moved = new Box(fields.MovedLow, fields.MovedHigh);
        if (!moved.IsNone)
        {
            var size = moved.High - moved.Low;
            var margin = new Vector3(MathF.Max(MathF.Max(size.X, MathF.Max(size.Y, size.Z)) * Reach, LeastReach));
            _field.Happens(new Box(moved.Low - margin, moved.High + margin));
        }
        var relit = new Box(fields.Glows.RelitLow, fields.Glows.RelitHigh);
        if (!relit.IsNone) _glow.Happens(new Box(relit.Low - new Vector3(GlowReach), relit.High + new Vector3(GlowReach)));
        LookAtLights(world, eye);
        if (isTurn) LookAtDay(world, framesATurn);
        var sky = new HashCode();
        var hasSky = Tell<Sky3D>(ref sky, world) | Tell<SkyPicture3D>(ref sky, world);
        var ambient = AmbientOf(world);
        Tell<Environment3D>(ref sky, world);
        var skyPrint = sky.ToHashCode();
        // How bright a sky is, is not known here: one that is another may be any times as bright.
        if (hasSky || _hadSky) _dimming.Shines(skyPrint == _skyPrint ? Dimming3D.Change.Same : Dimming3D.Change.Unknown);
        if (skyPrint != _skyPrint) _sky.Happens(Whole);
        (_skyPrint, _hadSky) = (skyPrint, hasSky);
        LookAtDimming(fields, ambient, framesATurn, isTurn);
        var isQuiet = surfaces == _surfaces && DarkFor > DarkenedTurns + DarkenedEasing && _field.IsOver && _glow.IsOver && _sky.IsOver;
        foreach (var light in _lights.Values) isQuiet &= light.Change.IsOver;
        (_surfaces, _quietFrames) = (surfaces, isQuiet ? _quietFrames + (isTurn ? 1 : 0) : 0);
    }

    /// <summary>How much brighter or darker all that shines became at once, and whether the lamps near the eye went dark: until they
    /// are lit again, what little still shines is not drowned in what the probes kept of them.</summary>
    private void LookAtDimming(DistanceFields3D fields, Vector3 ambient, int framesATurn, bool isTurn)
    {
        var glows = fields.Glows.Dimmed;
        _dimming.Shines(glows);
        if (_glowed && glows.Most <= 0) _dimming.IsGone();
        _glowed = glows.Most > 0;
        if (_dimming.End(_ambient, ambient))
            foreach (var light in _lights.Values) light.Shone = light.Bright;
        _ambient = ambient;
        if (_dimming.BeginsAnew) _beginning = framesATurn;
        else if (_beginning > 0 && isTurn) _beginning--;
        if (_dimming.NearLeft >= Dark) _lampsDarkFor = float.MaxValue;
        else if (_lampsDarkFor == float.MaxValue) _lampsDarkFor = 0;
        else if (isTurn) _lampsDarkFor += 1f / framesATurn;
    }

    /// <summary>The light from everywhere, in nits.</summary>
    private static Vector3 AmbientOf(GameWorld world)
    {
        foreach (var chunk in world.Entities.Query<Environment3D>())
            foreach (ref readonly var around in chunk.Column<Environment3D>(0)) return around.AmbientColor.LinearRgb * around.AmbientIntensity;
        var usual = new Environment3D();
        return usual.AmbientColor.LinearRgb * usual.AmbientIntensity;
    }

    /// <summary>Whether the suns, as high as they stand, and the sky went dark of late.</summary>
    private void LookAtDay(GameWorld world, int framesATurn)
    {
        var bright = 0f;
        var transforms = world.ModuleOrAdd<Transforms3D>();
        foreach (var chunk in world.Entities.Query<Transform3D, DirectionalLight3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var suns = chunk.Column<DirectionalLight3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < suns.Length; row++)
                if (transforms.TryResolve(entities[row], places[row], world.Time.Alpha, out var at)) bright += suns[row].Illuminance * MathF.Max(-at.Forward.Y, 0);
        }
        // A sky as bright everywhere lights the ground by pi times as many lux as it has nits.
        foreach (var chunk in world.Entities.Query<Environment3D>())
            foreach (ref readonly var around in chunk.Column<Environment3D>(0)) bright += around.AmbientIntensity * MathF.PI;
        _darkFor += 1f / framesATurn;
        _brightest = MathF.Max(_brightest * BrightestLeft, bright);
        if (bright < _brightest * Dark) (_brightest, _darkFor) = (bright, 0);
    }

    /// <summary>Tells of every sky of a kind; whether there is any.</summary>
    private static bool Tell<TSky>(ref HashCode told, GameWorld world) where TSky : unmanaged
    {
        var any = false;
        foreach (var chunk in world.Entities.Query<TSky>())
        {
            told.AddBytes(MemoryMarshal.AsBytes(chunk.Column<TSky>(0)));
            any |= chunk.Length > 0;
        }
        return any;
    }

    private static Box Whole => new(new Vector3(-Everywhere), new Vector3(Everywhere));

    private void LookAtLights(GameWorld world, Vector3 eye)
    {
        var transforms = world.ModuleOrAdd<Transforms3D>();
        LookAt<DirectionalLight3D>(world, transforms, eye, static light => (light with { Color = Color.White, Illuminance = 0 }, light.Color.LinearRgb * light.Illuminance, null));
        LookAt<PointLight3D>(world, transforms, eye, static light =>
            (light with { Color = Color.White, Intensity = 0 }, light.Color.LinearRgb * Candela(light.Intensity, light.Unit), light.Range));
        LookAt<SpotLight3D>(world, transforms, eye, static light =>
            (light with { Color = Color.White, Intensity = 0 }, light.Color.LinearRgb * Candela(light.Intensity, light.Unit), light.Range));
        LookAt<AreaLight3D>(world, transforms, eye, static light =>
            (light with { Color = Color.White, Intensity = 0 }, light.Color.LinearRgb * Candela(light.Intensity, light.Unit, light.Width * light.Height), light.Range + MathF.Max(light.Width, light.Height)));
        foreach (var (entity, light) in _lights)
        {
            if (light.Seen == _frame) continue;
            // One gone darkens where it lit, and is forgotten once that has settled.
            if (light.Seen == _frame - 1)
            {
                light.Change.Happens(light.Where);
                _dimming.Shines(light.Shone, Vector3.Zero, asItStood: true, near: 0);
                _dimming.IsGone();
                light.Bright = Vector3.Zero;
            }
            else if (light.Change.IsOver) _gone.Add(entity);
        }
        foreach (var entity in _gone) _lights.Remove(entity);
        _gone.Clear();
    }

    /// <summary>About how bright a lamp is, for one to be held against another.</summary>
    private static float Candela(float intensity, LightUnit3D unit, float area = 1) =>
        unit switch { LightUnit3D.Candela => intensity, LightUnit3D.Nits => intensity * area, _ => intensity / (4 * MathF.PI) };

    /// <summary>Every light of a kind, told of as <paramref name="told"/> has it: its settings but how bright it is, how bright it is, and how
    /// far it reaches, everywhere for none.</summary>
    private void LookAt<TLight>(GameWorld world, Transforms3D transforms, Vector3 eye, Func<TLight, (TLight Settings, Vector3 Bright, float? Reach)> told) where TLight : unmanaged
    {
        foreach (var chunk in world.Entities.Query<Transform3D, TLight>())
        {
            var places = chunk.Column<Transform3D>(0);
            var lights = chunk.Column<TLight>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < lights.Length; row++)
                if (transforms.TryResolve(entities[row], places[row], world.Time.Alpha, out var at))
                {
                    var (settings, bright, reach) = told(lights[row]);
                    Look(reach, settings, bright, entities[row], at, eye);
                }
        }
    }

    /// <summary>Whether a light, reaching so far (everywhere for a sun), is as it was the frame before, and how much brighter or darker.</summary>
    private void Look<TLight>(float? range, TLight settings, Vector3 bright, EntityId entity, in Transform3D at, Vector3 eye) where TLight : unmanaged
    {
        var hash = new HashCode();
        hash.AddBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<TLight>(ref settings)));
        hash.Add(at.Position);
        hash.Add(at.Rotation);
        var print = hash.ToHashCode();
        var where = range is { } reach ? new Box(at.Position - new Vector3(reach), at.Position + new Vector3(reach)) : Whole;
        if (range <= 0) bright = Vector3.Zero;
        if (!_lights.TryGetValue(entity, out var light)) _lights[entity] = light = new Light { Where = where, Print = ~print };
        if (light.Print != print || light.Bright != bright) light.Change.Happens(where.With(light.Where));
        // A sun lights the ground the more the higher it stands, a lamp what is near it.
        var apart = Vector3.DistanceSquared(at.Position, eye);
        var near = range is { } within ? apart < within * within ? 1 / MathF.Max(apart, 1) : 0 : MathF.Max(-at.Forward.Y, 0);
        _dimming.Shines(light.Shone, bright, light.Print == print, near);
        (light.Print, light.Bright, light.Where, light.Seen) = (print, bright, where, _frame);
    }

    /// <summary>The boxes the shaders were given last, for the tests to look into.</summary>
    internal ReadOnlySpan<(Box Where, float Keep, float Sure)> Stirred => _boxes.AsSpan(0, _boxCount);

    /// <summary>The block's stirred boxes, each with what the probes in it keep of their last light against
    /// <paramref name="hysteresis"/> elsewhere and how surely they are to; what a probe that missed a turn keeps and one whose light has settled, and for how long nothing has changed.</summary>
    public void Fill(ref GiBlock block, float hysteresis)
    {
        _boxCount = 0;
        var eased = MathF.Max(DarkFor - DarkenedTurns, 0) / DarkenedEasing;
        if (eased < 1) _boxes[_boxCount++] = (Whole, MathF.Min(float.Lerp(DarkenedHysteresis, hysteresis, eased), hysteresis), 1);
        Take(_field, hysteresis);
        Take(_glow, hysteresis);
        Take(_sky, hysteresis);
        foreach (var light in _lights.Values) Take(light.Change, hysteresis);
        for (var at = 0; at < MostBoxes; at++)
        {
            var (where, keep, sure) = at < _boxCount ? _boxes[at] : (new Box(), hysteresis, 0);
            block.StirLow[at] = new Vector4(Vector3.Clamp(where.Low, new Vector3(-Everywhere), new Vector3(Everywhere)), keep);
            block.StirHigh[at] = new Vector4(Vector3.Clamp(where.High, new Vector3(-Everywhere), new Vector3(Everywhere)), sure);
        }
        block.Stir = new Vector4(_boxCount, Hysteresis, Settled(hysteresis), _quietFrames);
        // Of the picture before only where it went dark at once: it may show things that shine and are not known here.
        block.Dimmed = new Vector4(_dimming.Times, _dimming.Times < Dark ? _dimming.Times : 1, _dimming.Around / GiRenderer3D.AtlasUnit, _beginning > 0 ? 1 : 0);
    }

    /// <summary>What a probe keeps where the light has settled.</summary>
    private static float Settled(float hysteresis) => MathF.Min(MathF.Pow(hysteresis, 1 / SettledTimes), MathF.Max(MostKept, hysteresis));

    private void Take(Change change, float hysteresis)
    {
        if (change.IsOver) return;
        var (where, keep, sure) = (change.Where, change.Keep(hysteresis), change.Sure);
        if (_boxCount < MostBoxes)
        {
            _boxes[_boxCount++] = (where, keep, sure);
            return;
        }
        // No box left: it shares the one that grows least by it.
        var (chosen, least) = (0, float.MaxValue);
        for (var at = 0; at < MostBoxes; at++)
        {
            var grown = _boxes[at].Where.With(where).Across - _boxes[at].Where.Across;
            if (grown < least) (chosen, least) = (at, grown);
        }
        ref var box = ref _boxes[chosen];
        box = (box.Where.With(where), MathF.Min(box.Keep, keep), MathF.Max(box.Sure, sure));
    }
}
