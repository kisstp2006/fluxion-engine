// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>A light's view this frame: its matrices, where its tile is, and what the shaders read of it.</summary>
internal struct ShadowView
{
    /// <summary>From the world to the window's clip space, depth reversed; and to the window's texels.</summary>
    public Matrix4x4 ViewProjection, Lookup;
    /// <summary>The tile's left and top in the atlas, and how far round the window is wrapped in it.</summary>
    public Vector4 Tile;
    /// <summary>The window's side in texels, a texel's width (a unit away for a lamp), its near and far.</summary>
    public Vector4 Info;
    /// <summary>Where the light is (w nought) or the way it shines (w one).</summary>
    public Vector4 Light;
    /// <summary>Texels a unit of error covers, for the levels of detail.</summary>
    public float Detail;
    public bool Perspective;
    /// <summary>Whether something that moves is drawn over what stands still in it this frame.</summary>
    public bool Moves;
    /// <summary>Its lamp lights nothing now: nothing is drawn into it until it does.</summary>
    public bool Waits;
    /// <summary>Its light shows dust of its own in the air.</summary>
    public bool ShowsDust;
    /// <summary>It is a plain shadow, in which those that move are drawn anew in turns: in the frames that leave <see cref="Turn"/>.</summary>
    public bool IsPlain;
    public int Turn;
    /// <summary>Its moments are kept for somebody who reads them, and whether they are made anew: nobody read them last frame.</summary>
    public bool HasMoments, MomentsAnew;
    /// <summary>Where in its window glass colours its light; empty where there is none.</summary>
    public TexelRect Glass;
    public int Entry;
    /// <summary>A lamp view's place and axis, and how many texels a unit across covers a unit along it.</summary>
    public Vector3 Place, Axis;
    /// <summary>The way an area light shines, whose shadow nothing behind it asks for; nought for a lamp that shines all round.</summary>
    public Vector3 Facing;
    public float Scale, Near;
    /// <summary>A sun view's axes and window origin, in its texels of the world.</summary>
    public Vector3 Right, Up;
    public float Texel;
    public int OriginX, OriginY;
}

/// <summary>A rectangle of a view's window to draw, clear or copy this frame.</summary>
internal readonly record struct ShadowPiece(int View, TexelRect Rect);

/// <summary>Whose shadows are read by their moments: nobody's, those of the lights that show dust, or every light's.</summary>
internal enum MomentReaders : byte { Nobody, Dust, Everything }

/// <summary>What a light asks of the atlas, gathered with the lights.</summary>
internal struct ShadowRequest
{
    public EntityId Light;
    public bool Sun;
    /// <summary>It shows dust of its own in the air.</summary>
    public bool ShowsDust;
    /// <summary>Its record among the suns or the binned lights, before they are sorted; <see cref="LightList.LeftOut"/> of a lamp that has none.</summary>
    public int Index;
    public uint Kind;
    public Vector3 Place, Forward;
    public float Range, Radius, ConeTangent, AngularSize;
    public Shadow3D Settings;
}

/// <summary>Plans the atlas each frame: which lights' views it holds and where, the sun's cascades fitted to the depth
/// the camera saw and scrolled as it moves, so that only what comes into them is drawn; the lamps that light the most
/// of the screen; and the pieces of each view to draw again: where it is new, where a still caster changed, where those
/// that move are now and were.</summary>
internal sealed class ShadowPlanner
{
    /// <summary>A cascade's sphere is kept while it is no more than this much wider than it must be, and its radius is a
    /// whole number of these parts of a metre.</summary>
    private const float KeptWider = 1.25f, RadiusSteps = 16;
    /// <summary>The narrowest and widest a spot's cone may be, as its outer angle's tangent.</summary>
    private const float LeastTangent = 0.01f, MostTangent = 100;
    /// <summary>A cube's face turned this far from the way an area light shines, as a cosine, is behind it.</summary>
    private const float BehindArea = -0.7f;
    /// <summary>The sphere that holds a cube face's part of a light's reach, from its middle: half the root of three.</summary>
    private const float FaceSphere = 0.8661f;
    public const int MostViews = 400;
    private const int CubeFaces = 6, BoxCorners = 8;
    /// <summary>A view of a lamp shows more than its face of the cube, by a border as wide as the soft edge of a shadow is there, so that the two faces
    /// beside an edge of the cube both show all of it: so many texels at least, and as this share of its side at most.</summary>
    private const int LeastBorder = 8, BorderShare = 4;
    /// <summary>From this share of a lamp's range on its borders are as wide as its light is seen from there. Nearer to it a soft edge is narrower at an
    /// edge of the cube.</summary>
    private const float SoftFrom = 0.1f;
    /// <summary>How many times a lamp's tile's side is doubled at most, to fill the lamps' part of the atlas.</summary>
    private const int MostDoublings = 2;
    /// <summary>A plain shadow, which a lamp past the most has: how many times its tiles' sides are halved, and in how many frames those that move are
    /// drawn in it once.</summary>
    private const int PlainerBy = 1, PlainTurns = 4;
    /// <summary>A sun's view has a tile of the atlas's side over this at least. One with twice the side takes the room of four.</summary>
    private const int SunPart = 4, SunTilesInAtlas = SunPart * SunPart, FinerTakes = 4;
    /// <summary>What a shadow that lets through all of its light adds to the count of its views: less than a half, so that the count is read as it is.</summary>
    internal const float ShadowLetThrough = 0.25f;
    /// <summary>A lamp's tile when many share the atlas, as a part of its side: a cube's face and a spot's one view.</summary>
    private const int FacePart = 16, SpotPart = 8;
    /// <summary>How far off a lamp is, as its range over its distance, for its tile to be a half and a quarter of that
    /// side; one farther still takes an eighth.</summary>
    private const float HalfTileShare = 1, QuarterTileShare = 0.4f, EighthTileShare = 0.15f;
    /// <summary>A range or a distance is never taken to be less, in metres.</summary>
    private const float LeastDistance = 1e-3f;
    /// <summary>A sun's cascades reach this far behind their window toward the light at least, as many times its radius; and
    /// no less than the sun shadows, for a small window near the eye to hold the roof over it.</summary>
    private const float ReachBehind = 2;
    /// <summary>How far a lamp's view begins, as a share of its range, and the least and most of it.</summary>
    private const float NearShare = 1f / 500, LeastNear = 0.02f, MostNear = 0.5f;
    /// <summary>Texels of error the shadows let a coarser level show.</summary>
    private const float ErrorTexels = 2;
    /// <summary>A tile unused this many frames is given back.</summary>
    private const int UnusedFrames = 120;
    /// <summary>A sun's reach in the frame: the depth seen grows at once, and shrinks only below this share.</summary>
    private const float ShrinkBelow = 0.6f;
    /// <summary>A sun's cascade window scrolls in steps of its side over this.</summary>
    private const int ScrollSteps = 32;
    /// <summary>The most views a sun's shadow is split into.</summary>
    public const int MostSunCascades = 4;
    /// <summary>In so many pieces the still casters are copied at most before each view's are one.</summary>
    private const int MostCopyPieces = 2048;
    /// <summary>A caster counts as where it was while it moves by less than a texel of a view over this; where more than so many move, nobody asks.</summary>
    private const float StepsInTexel = 4;
    private const int MostWatched = 512;
    /// <summary>A sun's view stays as it is while the sun turns by less than this share of its own width, or by so little that what stands half the view's window
    /// away shifts its shadow by less than a texel over <see cref="StepsInTexel"/>.</summary>
    private const float TurnInWidth = 1f / 16;
    private const long NotDrawn = long.MinValue;

    private static readonly Matrix4x4 Reversed = new(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, -1, 0, 0, 0, 1, 1);
    private static readonly Vector3[] FaceAxes = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ];

    /// <summary>The frame's most cascades a sun takes, and whether short rays through the frame's depth add the
    /// shadows too fine for the atlas.</summary>
    private int _mostSunCascades = MostSunCascades;
    /// <summary>Whether a lamp got a smaller tile than it wanted, in this frame and in the last.</summary>
    private bool _short, _wasShort;
    private bool _contact = true;

    private struct Entry
    {
        public (EntityId Light, int View) Key;
        public bool Live, Drawn;
        public int Level;
        public (int X, int Y) At;
        public long Used;
        public Vector4 SignatureA, SignatureB;
        public int OriginX, OriginY;
        public TexelRect Dirty, Rows;
        /// <summary>Where those that move are, and where they were last frame.</summary>
        public TexelSquares Marked, MarkedBefore;
        /// <summary>How those that move stand in the view now, and how they stood as they were last drawn.</summary>
        public long Movers, MoversDrawn;
        /// <summary>Its moments are as what is drawn in it.</summary>
        public bool HasMoments;
        /// <summary>How the glass drawn for it looked (<see cref="ShadowGlass3D"/>); nought for none.</summary>
        public int GlassDrawn;
    }

    private sealed class SunState
    {
        public float Near, Far;
        /// <summary>They were fitted to what the camera saw, and are not as far as the sun shadows because nobody knew that yet.</summary>
        public bool IsFitted;
        public long Used;
        /// <summary>The way each view was last drawn along.</summary>
        public readonly Vector3[] Ways = new Vector3[MostSunCascades + 1];
        public readonly float[] Radii = new float[MostSunCascades + 1], Lows = new float[MostSunCascades + 1], Highs = new float[MostSunCascades + 1];
    }

    private readonly ShadowTiles _tiles;
    private readonly Dictionary<(EntityId, int), int> _entries = new(256);
    private readonly Dictionary<EntityId, SunState> _suns = new(4);
    private Entry[] _entryList = new Entry[256];
    private int _entryCount;
    private readonly Stack<int> _freeEntries = new(64);
    private readonly ShadowView[] _views = new ShadowView[MostViews];
    private readonly float[] _scores = new float[1024];
    private readonly int[] _order = new int[1024];
    private long _frame;

    public ShadowPlanner(int atlasSide) => _tiles = new ShadowTiles(atlasSide);

    public int AtlasSide => _tiles.Side;

    public MomentReaders MomentReaders { get; set; }
    public int ViewCount { get; private set; }
    /// <summary>The lamps the camera sees that ask for a shadow and got none: past the most, or past what the views hold.</summary>
    public int LampsWithout { get; private set; }
    /// <summary>The part of the atlas the lamps' tiles are made larger to fill, the rest being the suns'.</summary>
    public float LampsShare { get; set; } = UsualLampsShare;
    public const float UsualLampsShare = 0.5f;
    public ReadOnlySpan<ShadowView> Views => _views.AsSpan(0, ViewCount);
    /// <summary>What to clear and draw again in the still atlas, and what to copy from it into the one the lit passes read.</summary>
    public List<ShadowPiece> StillPieces { get; } = new(64);
    public List<ShadowPiece> CopyPieces { get; } = new(64);
    /// <summary>Where the casters that move are drawn this frame: one piece of a view holds all of them, as in two a caster may be drawn twice.</summary>
    public List<ShadowPiece> MoverPieces { get; } = new(64);

    /// <summary>Every view drawn again from nothing: the atlas was made anew, or a list overflowed.</summary>
    public void Forget()
    {
        for (var at = 0; at < _entryCount; at++) _entryList[at].Drawn = false;
    }

    /// <summary>The frame's views for the requests the lights made, the first <paramref name="mostLamps"/> lamps by
    /// how much of the screen they light, each light's views written into its record's texels 6 and 7; then the pieces
    /// to draw.</summary>
    public void Plan(LightList lights, in CameraView3D camera, float cameraNear, float seenNear, float seenFar, int mostLamps,
                     int mostSunCascades, bool contact, ShadowCasters casters, GpuScene scene)
    {
        (_mostSunCascades, _contact) = (Math.Clamp(mostSunCascades, 1, MostSunCascades), contact);
        _frame++;
        ViewCount = 0;
        StillPieces.Clear();
        CopyPieces.Clear();
        MoverPieces.Clear();
        var requests = lights.ShadowRequests;
        var suns = lights.ShadowSuns;
        var sunRoom = SunTilesInAtlas * (requests.Length > suns ? 1 - LampsShare : 1) / Math.Max(suns, 1);
        Span<Vector4> planes = stackalloc Vector4[CameraView3D.FrustumPlanes];
        CameraView3D.Planes(camera.PlainViewProjection, planes);
        var lamps = 0;
        for (var at = 0; at < requests.Length; at++)
        {
            ref readonly var request = ref requests[at];
            if (request.Sun)
            {
                PlanSun(request, lights, camera, cameraNear, seenNear, seenFar, sunRoom);
                continue;
            }
            if (lamps >= _scores.Length) continue;
            var score = Coverage(request, camera, planes);
            if (score <= 0) continue;
            _scores[lamps] = -score;
            _order[lamps++] = at;
        }
        Array.Sort(_scores, _order, 0, lamps);
        // A lamp past the most has a plainer shadow rather than none, so that it does not shine through walls.
        var full = Math.Min(lamps, mostLamps);
        LampsWithout = mostLamps > 0 ? 0 : lamps;
        lamps -= LampsWithout;
        var doublings = Doublings(requests, _order.AsSpan(0, lamps), full, camera);
        (_wasShort, _short) = (_short, false);
        for (var at = 0; at < lamps; at++)
        {
            var views = ViewCount;
            PlanLamp(requests[_order[at]], lights, camera, planes, at < full ? doublings : -PlainerBy, isPlain: at >= full);
            if (ViewCount == views) LampsWithout++;
        }
        GiveBackUnused();
        MarkChanges(casters, scene);
    }

    /// <summary>The side of a lamp's tiles when many share the atlas: smaller the farther off it is.</summary>
    private int LeastTileSide(in ShadowRequest request, in CameraView3D camera)
    {
        var share = request.Range / MathF.Max(Vector3.Distance(camera.Eye, request.Place), LeastDistance);
        var smaller = share >= HalfTileShare ? 0 : share >= QuarterTileShare ? 1 : share >= EighthTileShare ? 2 : 3;
        return _tiles.Side / (request.Kind == LightList.KindSpot ? SpotPart : FacePart) >> smaller;
    }

    /// <summary>How many times every lamp's tile can have its side doubled with all of them still in the lamps' part of
    /// the atlas: a lamp alone is as sharp as the atlas can make it.</summary>
    private int Doublings(ReadOnlySpan<ShadowRequest> requests, ReadOnlySpan<int> lamps, int full, in CameraView3D camera)
    {
        var (texels, plain) = (0f, 0f);
        for (var at = 0; at < lamps.Length; at++)
        {
            ref readonly var lamp = ref requests[lamps[at]];
            float side = LeastTileSide(lamp, camera);
            var faces = lamp.Kind == LightList.KindSpot ? 1 : CubeFaces;
            if (at < full) texels += side * side * faces;
            else plain += side * side * faces / (1 << 2 * PlainerBy);
        }
        if (texels == 0) return 0;
        var room = ((float)_tiles.Side * _tiles.Side * LampsShare - plain) / texels;
        // Doubling a side takes four times the room.
        return room < 1 ? 0 : Math.Clamp((int)MathF.Floor(MathF.Log2(room) / 2), 0, MostDoublings);
    }

    /// <summary>How much of the screen a lamp lights, about: its sphere's size seen from the camera, if the camera sees it,
    /// and among those the camera is in the sphere of, the more the deeper it is in it.</summary>
    private static float Coverage(in ShadowRequest request, in CameraView3D camera, ReadOnlySpan<Vector4> planes)
    {
        foreach (var plane in planes)
            if (Vector3.Dot(new Vector3(plane.X, plane.Y, plane.Z), request.Place) + plane.W < -request.Range) return 0;
        var share = request.Range / MathF.Max(Vector3.Distance(camera.Eye, request.Place), LeastDistance);
        return share * share;
    }

    private float ContactOf(in Shadow3D settings) => _contact ? MathF.Max(settings.ContactLength, 0) : 0;

    /// <summary>The size of a light as its shadow's edge grows by it.</summary>
    private static float SizeOf(in Shadow3D settings, float size) => MathF.Max(size, 0) * MathF.Max(settings.Softness, 0);

    /// <summary>A light's count of views as its texel holds it, with the share of the light that its shadow lets through beside it.</summary>
    private static float ViewsOf(in Shadow3D settings, int count) => count + (1 - Math.Clamp(settings.Strength, 0, 1)) * ShadowLetThrough;

    /// <summary>A sun's views, which may take the place of <paramref name="room"/> of the smallest tiles such a view has.</summary>
    private void PlanSun(in ShadowRequest request, LightList lights, in CameraView3D camera, float cameraNear, float seenNear, float seenFar, float room)
    {
        var settings = request.Settings;
        var count = Math.Clamp(settings.Cascades, 1, _mostSunCascades);
        var finer = Math.Clamp(settings.CascadeSplit, 0, 1);
        if (ViewCount + count + 1 > MostViews) return;
        // Every view is as fine as its smallest tile makes it, and as many of the near ones as there is room for twice as fine.
        var finerViews = (int)((room - (count + 1)) / (FinerTakes - 1));
        var reach = MathF.Max(settings.MaxDistance, cameraNear * 2);
        var near = cameraNear;
        var far = reach;
        var isFitted = seenFar > seenNear && seenFar > 0;
        if (isFitted)
        {
            near = Math.Clamp(seenNear, cameraNear, reach * 0.5f);
            far = Math.Clamp(seenFar, near * 2, reach);
        }
        // Quarter octaves, both ends only coming closer once well inside, so the cascades keep still as the camera does.
        near = MathF.Pow(2, MathF.Floor(MathF.Log2(near) * 4) / 4);
        far = MathF.Min(MathF.Pow(2, MathF.Ceiling(MathF.Log2(far) * 4) / 4), reach);
        if (!_suns.TryGetValue(request.Light, out var state)) _suns[request.Light] = state = new SunState();
        var isAsBefore = state.IsFitted == isFitted && state.Far > 0;
        if (isAsBefore && far <= state.Far && far >= state.Far * ShrinkBelow && near >= state.Near && near * ShrinkBelow <= state.Near) (near, far) = (state.Near, state.Far);
        (state.Near, state.Far, state.IsFitted, state.Used) = (near, far, isFitted, _frame);
        var sunWay = Vector3.Normalize(request.Forward);
        var hasFollowed = false;
        // The camera's half width and height a unit away (a perspective one's) or anywhere (an orthographic one's), to
        // the farther edge of an off-axis one, so that the slices hold its corners.
        var projection = camera.Projection;
        var (tanX, tanY) = ((1 + MathF.Abs(projection.M31)) / projection.M11, (1 + MathF.Abs(projection.M32)) / projection.M22);
        var first = ViewCount;
        // The depth seen is of some frames past: what has come into view since, past a door that opens or right before the
        // eye, may be out of every cascade fitted to it, and is looked up in one more view over all the sun shadows,
        // where the last of them does not hold all that.
        var holdsAll = false;
        for (var cascade = 0; cascade <= count && !(cascade == count && holdsAll); cascade++)
        {
            var whole = cascade == count;
            var side = _tiles.Side / SunPart * (cascade < finerViews ? 2 : 1);
            var shown = MathF.Max(2 / (side * StepsInTexel), SizeOf(settings, request.AngularSize) * TurnInWidth);
            var way = Follow(ref state.Ways[cascade], sunWay, shown, ref hasFollowed);
            var right = Vector3.Normalize(Vector3.Cross(Axes.Beside(way), -way));
            var up = Vector3.Cross(-way, right);
            var low = whole ? cameraNear : Split(near, far, cascade, count, finer);
            var high = whole ? reach : Split(near, far, cascade + 1, count, finer);
            // The slice's sphere: on the camera's axis, as small as holds its corners, a sixteenth of a unit more.
            float middle, radius;
            if (camera.Orthographic)
            {
                middle = (low + high) * 0.5f;
                radius = MathF.Sqrt((high - middle) * (high - middle) + tanX * tanX + tanY * tanY);
            }
            else
            {
                var slope = tanX * tanX + tanY * tanY;
                middle = MathF.Min((low + high) * 0.5f * (1 + slope), high);
                radius = MathF.Sqrt(MathF.Max((middle - low) * (middle - low) + low * low * slope, (high - middle) * (high - middle) + high * high * slope));
            }
            // As much wider as a scroll step, so the window holds the slice wherever the step leaves it.
            radius = MathF.Ceiling(radius * (1 + 1f / ScrollSteps) * RadiusSteps) / RadiusSteps;
            var kept = state.Radii[cascade];
            if (kept >= radius && kept <= radius * KeptWider) radius = kept;
            state.Radii[cascade] = radius;
            holdsAll = far >= reach && middle <= radius;
            var centre = camera.Eye + camera.Forward * middle;
            // Its depth: from far enough toward the light to hold what casts into it, in steps of its radius, kept while
            // what it must hold is inside.
            var along = Vector3.Dot(centre, way);
            var wantedLow = along - radius - MathF.Max(ReachBehind * radius, reach);
            var wantedHigh = along + radius;
            var (depthLow, depthHigh) = (state.Lows[cascade], state.Highs[cascade]);
            if (!(depthHigh > depthLow && wantedLow >= depthLow && wantedHigh <= depthHigh && depthHigh - depthLow <= wantedHigh - wantedLow + 2 * radius))
            {
                depthLow = MathF.Floor(wantedLow / radius) * radius - radius * 0.5f;
                depthHigh = MathF.Ceiling(wantedHigh / radius) * radius + radius * 0.5f;
            }
            state.Lows[cascade] = depthLow;
            state.Highs[cascade] = depthHigh;
            var entry = Take(request.Light, cascade, _tiles.LevelOf(side), new Vector4(way, radius), new Vector4(depthLow, depthHigh, side, 0));
            if (entry < 0)
            {
                if (whole) break;
                return;
            }
            ref var kept2 = ref _entryList[entry];
            var tileSide = _tiles.SideOf(kept2.Level);
            var texel = 2 * radius / tileSide;
            // The window scrolls a step at a time, so a camera walking redraws a strip now and then, not every frame.
            var step = Math.Max(tileSide / ScrollSteps, 1);
            var originX = (int)MathF.Round(Vector3.Dot(centre, right) / (texel * step)) * step;
            var originY = (int)MathF.Round(Vector3.Dot(centre, up) / (texel * step)) * step;
            Scroll(ref kept2, originX, originY, tileSide);
            var scale = 2 / (tileSide * texel);
            var depth = 1 / (depthHigh - depthLow);
            var viewProjection = new Matrix4x4(
                right.X * scale, up.X * scale, -way.X * depth, 0,
                right.Y * scale, up.Y * scale, -way.Y * depth, 0,
                right.Z * scale, up.Z * scale, -way.Z * depth, 0,
                -originX * texel * scale, -originY * texel * scale, depthHigh * depth, 1);
            ref var view = ref _views[ViewCount++];
            view = default;
            view.ViewProjection = viewProjection;
            view.Lookup = viewProjection * ToTexels(tileSide);
            view.Tile = new Vector4(kept2.At.X, kept2.At.Y, Modulo(originX - tileSide / 2, tileSide), Modulo(-(originY + tileSide / 2), tileSide));
            view.Info = new Vector4(tileSide, texel, depthLow, depthHigh);
            view.Light = new Vector4(way, 1);
            view.ShowsDust = request.ShowsDust;
            view.Detail = 1 / (texel * ErrorTexels);
            view.Entry = entry;
            (view.Right, view.Up, view.Texel, view.OriginX, view.OriginY) = (right, up, texel, originX, originY);
            view.Place = Vector3.Zero;
            view.Axis = way;
            view.Near = depthLow;
        }
        var record = lights.Record(true, request.Index);
        var size = MathF.Tan(MathF.Max(request.AngularSize, 0) * 0.5f);
        record.Put(LightTexel.Soft, new Vector4(reach, MathF.Max(settings.Blur, 0), SizeOf(settings, size), ContactOf(settings)));
        record.Put(LightTexel.Shadow, new Vector4(first, ViewsOf(settings, ViewCount - first), settings.Bias, settings.NormalBias));
    }

    /// <summary>The way one of a sun's views is drawn along: as it was, until the sun has turned by as much as is <paramref name="shown"/>. Of the views that wait
    /// for that one follows in a frame, so that a day that passes slowly draws no frame's shadows all at once; one that is late by twice as much does not wait.</summary>
    private static Vector3 Follow(ref Vector3 drawn, Vector3 sunWay, float shown, ref bool hasFollowed)
    {
        if (Vector3.Distance(drawn, sunWay) > (hasFollowed ? shown * 2 : shown)) (drawn, hasFollowed) = (sunWay, true);
        return drawn;
    }

    /// <summary>Where the split between cascades <paramref name="at"/> - 1 and <paramref name="at"/> is: as far
    /// again each time by <paramref name="finer"/> (<see cref="Shadow3D.CascadeSplit"/>), and evenly for the rest.</summary>
    private static float Split(float near, float far, int at, int count, float finer)
    {
        var share = (float)at / count;
        var even = near + (far - near) * share;
        var spread = near * MathF.Pow(far / near, share);
        return even + (spread - even) * finer;
    }

    /// <summary>A sun's window moved by whole texels: what comes into it is drawn; moved too far, all of it.</summary>
    private static void Scroll(ref Entry entry, int originX, int originY, int side)
    {
        if (entry.Drawn)
        {
            var (across, down) = (originX - entry.OriginX, originY - entry.OriginY);
            if (Math.Abs(across) >= side / 2 || Math.Abs(down) >= side / 2) entry.Drawn = false;
            else
            {
                if (across > 0) entry.Dirty = entry.Dirty.Union(new TexelRect(side - across, 0, side, side));
                else if (across < 0) entry.Dirty = entry.Dirty.Union(new TexelRect(0, 0, -across, side));
                // A diagonal scroll exposes two strips. Their bounding box would redraw the entire cascade.
                var left = Math.Max(0, -across);
                var right = Math.Min(side, side - across);
                if (down > 0) entry.Rows = new TexelRect(left, 0, right, down);
                else if (down < 0) entry.Rows = new TexelRect(left, side + down, right, side);
                // Last frame's moving shadows have to be erased in the new window's coordinates.
                entry.Marked.Shift(-across, down, side);
            }
        }
        entry.OriginX = originX;
        entry.OriginY = originY;
    }

    private void PlanLamp(in ShadowRequest request, LightList lights, in CameraView3D camera, ReadOnlySpan<Vector4> planes, int doublings, bool isPlain)
    {
        var settings = request.Settings;
        var spot = request.Kind == LightList.KindSpot;
        var faces = spot ? 1 : CubeFaces;
        if (ViewCount + faces > MostViews) return;
        var range = MathF.Max(request.Range, LeastDistance);
        var wanted = doublings < 0 ? LeastTileSide(request, camera) >> -doublings : LeastTileSide(request, camera) << doublings;
        var near = Math.Clamp(range * NearShare, LeastNear, MostNear);
        var way = Vector3.Normalize(request.Forward);
        var first = ViewCount;
        for (var face = 0; face < faces; face++)
        {
            var axis = spot ? way : FaceAxes[face];
            var halfTangent = spot ? Math.Clamp(request.ConeTangent, LeastTangent, MostTangent) : 1;
            // A face the camera does not see, or behind an area light, keeps the smallest tile.
            var level = _tiles.LevelOf(wanted);
            if (!spot && (!FaceSeen(request.Place, axis, range, planes) || (request.Kind is LightList.KindRectangle or LightList.KindDisc && Vector3.Dot(axis, way) < BehindArea))) level = 0;
            var entry = Take(request.Light, face, level, new Vector4(request.Place, range), new Vector4(axis * halfTangent, near));
            if (entry < 0)
            {
                // Without a tile for each of its faces it has no shadow, and is counted as without. The faces that have
                // one are drawn whole when they are next asked for: what changes meanwhile is not marked in them.
                for (var at = first; at < ViewCount; at++) _entryList[_views[at].Entry].Drawn = false;
                ViewCount = first;
                return;
            }
            ref var kept = ref _entryList[entry];
            var side = _tiles.SideOf(kept.Level);
            var seen = spot ? 0 : SizeOf(settings, request.Radius) / (range * SoftFrom);
            var most = side / BorderShare;
            var border = Math.Clamp((int)MathF.Ceiling(seen / (1 + seen) * side / 2), Math.Min(LeastBorder, most), most);
            var widened = halfTangent * side / (side - 2f * border);
            var up = Axes.Beside(axis);
            var look = Matrix4x4.CreateLookAt(request.Place, request.Place + axis, up);
            var projection = Matrix4x4.CreatePerspectiveFieldOfView(2 * MathF.Atan(widened), 1, near, range) * Reversed;
            var viewProjection = look * projection;
            ref var view = ref _views[ViewCount++];
            view = default;
            view.ViewProjection = viewProjection;
            view.Lookup = viewProjection * ToTexels(side);
            view.Tile = new Vector4(kept.At.X, kept.At.Y, 0, 0);
            view.Info = new Vector4(side, 2 * widened / side, near, range);
            view.Light = new Vector4(request.Place, 0);
            view.Perspective = true;
            view.Facing = request.Kind is LightList.KindRectangle or LightList.KindDisc ? way : Vector3.Zero;
            view.Detail = side / (2 * widened * ErrorTexels);
            view.Entry = entry;
            view.Waits = request.Index == LightList.LeftOut;
            view.ShowsDust = request.ShowsDust;
            (view.IsPlain, view.Turn) = (isPlain, _views[first].Entry % PlainTurns);
            (view.Place, view.Axis, view.Scale, view.Near) = (request.Place, axis, side / (2 * widened), near);
        }
        if (request.Index == LightList.LeftOut) return;
        var record = lights.Record(false, request.Index);
        var coneTangent = ((ReadOnlySpan<float>)record).Get(LightTexel.Soft).X;
        record.Put(LightTexel.Soft, coneTangent, MathF.Max(settings.Blur, 0), SizeOf(settings, request.Radius), isPlain ? 0 : ContactOf(settings));
        record.Put(LightTexel.Shadow, new Vector4(first, ViewsOf(settings, ViewCount - first), settings.Bias, settings.NormalBias));
    }

    /// <summary>Whether the camera sees any of a cube's face: the sphere round its pyramid meets the frustum.</summary>
    private static bool FaceSeen(Vector3 place, Vector3 axis, float range, ReadOnlySpan<Vector4> planes)
    {
        var centre = place + axis * (range * 0.5f);
        var radius = range * FaceSphere;
        foreach (var plane in planes)
            if (Vector3.Dot(new Vector3(plane.X, plane.Y, plane.Z), centre) + plane.W < -radius) return false;
        return true;
    }

    /// <summary>The entry of a light's view, its tile of <paramref name="level"/> kept if it is that size and its
    /// signature is the same, drawn again if not; the oldest unused tiles given up when there is no room, and the tile it
    /// has kept, or a smaller one taken, when there is still none.</summary>
    private int Take(EntityId light, int view, int level, Vector4 signatureA, Vector4 signatureB)
    {
        var had = _entries.TryGetValue((light, view), out var index);
        var smallest = had && _entryList[index].Level < level ? _entryList[index].Level + 1 : 0;
        // A tile one level larger than wanted is kept too, so that a lamp near a size's edge does not change tile every
        // frame, unless another lamp had to do with less for it.
        if (had && (_entryList[index].Level == level || (_entryList[index].Level == level + 1 && !_wasShort))) return Keep(index, signatureA, signatureB);
        if (had && smallest == 0) Release(index);
        // A lamp that has a tile takes a larger one only from what no lamp used last frame. One that has none may take
        // the tile of a lamp that lights less of the screen, and was not given its own yet this frame.
        var mayTakeUsed = smallest == 0;
        for (var tried = level; tried >= smallest; tried--)
        {
            if (!TryTakeTile(tried, _frame - 1, out var at) && !(mayTakeUsed && TryTakeTile(tried, _frame, out at))) continue;
            _short |= tried < level;
            if (smallest > 0) Release(index);
            index = _freeEntries.Count > 0 ? _freeEntries.Pop() : _entryCount++;
            if (index >= _entryList.Length) Array.Resize(ref _entryList, _entryList.Length * 2);
            _entryList[index] = new Entry
            {
                Key = (light, view), Live = true, Level = tried, At = at, Used = _frame, SignatureA = signatureA, SignatureB = signatureB,
            };
            _entries[(light, view)] = index;
            return index;
        }
        _short = true;
        return smallest > 0 ? Keep(index, signatureA, signatureB) : -1;
    }

    /// <summary>A light's view keeps its tile, to be drawn again if the light is not as it was.</summary>
    private int Keep(int index, Vector4 signatureA, Vector4 signatureB)
    {
        ref var kept = ref _entryList[index];
        if (kept.Used != _frame - 1 || kept.SignatureA != signatureA || kept.SignatureB != signatureB) kept.Drawn = false;
        (kept.SignatureA, kept.SignatureB, kept.Used) = (signatureA, signatureB, _frame);
        return index;
    }

    /// <summary>A free tile, those last used before frame <paramref name="usedBefore"/> given up for it, the oldest
    /// first.</summary>
    private bool TryTakeTile(int level, long usedBefore, out (int X, int Y) at)
    {
        while (true)
        {
            if (_tiles.TryTake(level, out at)) return true;
            var oldest = -1;
            for (var index = 0; index < _entryCount; index++)
                if (_entryList[index].Live && _entryList[index].Used < usedBefore && (oldest < 0 || _entryList[index].Used < _entryList[oldest].Used)) oldest = index;
            if (oldest < 0) return false;
            Release(oldest);
        }
    }

    private void Release(int index)
    {
        ref var entry = ref _entryList[index];
        _tiles.Give(entry.Level, entry.At);
        entry.Live = false;
        _entries.Remove(entry.Key);
        _freeEntries.Push(index);
    }

    private void GiveBackUnused()
    {
        for (var index = 0; index < _entryCount; index++)
            if (_entryList[index].Live && _entryList[index].Used < _frame - UnusedFrames) Release(index);
    }

    /// <summary>Each view's pieces: all of it where it is new, where the still casters changed, and where those that
    /// move are now and were last frame. A view that waits gathers what changes in it until its lamp lights something.</summary>
    private void MarkChanges(ShadowCasters casters, GpuScene scene)
    {
        var areWatched = casters.Moving.Count <= MostWatched;
        for (var at = 0; at < ViewCount; at++)
        {
            ref var view = ref _views[at];
            ref var entry = ref _entryList[view.Entry];
            var side = (int)view.Info.X;
            view.HasMoments = MomentReaders == MomentReaders.Everything || (MomentReaders == MomentReaders.Dust && view.ShowsDust);
            view.MomentsAnew = view.HasMoments && !entry.HasMoments;
            entry.HasMoments = view.HasMoments;
            if (!entry.Drawn || casters.AllChanged) entry.Dirty = TexelRect.Whole(side);
            else foreach (var sphere in casters.Changed) entry.Dirty = entry.Dirty.Union(RectOf(view, sphere, side));
            if (view.Waits)
            {
                entry.MoversDrawn = NotDrawn;
                continue;
            }
            (entry.MarkedBefore, entry.Marked, entry.Movers) = (entry.Marked, default, 0);
        }
        foreach (var slot in casters.Moving)
        {
            ref readonly var instance = ref scene.Instances[slot];
            if ((instance.Flags & (uint)InstanceFlags.CastsShadow) == 0 || instance.Layers == 0 || instance.Sphere.W <= 0) continue;
            var isNew = !areWatched || casters.LooksNew(scene, slot);
            var box = scene.BoxAt(slot);
            var inSun = new BoxInSun();
            for (var at = 0; at < ViewCount; at++)
            {
                ref readonly var view = ref _views[at];
                var side = (int)view.Info.X;
                if (view.Waits || view.Perspective && Behind(view, instance.Sphere)) continue;
                var rect = view.Perspective ? RectOf(view, box, RectOf(view, instance.Sphere, side)) : RectOf(view, inSun.Of(view, box), side);
                if (rect.IsEmpty) continue;
                ref var entry = ref _entryList[view.Entry];
                entry.Marked.Mark(rect, side);
                entry.Movers += isNew ? _frame : StandingOf(view, slot, instance);
            }
        }
        for (var at = 0; at < ViewCount; at++)
        {
            if (_views[at].Waits) continue;
            ref var entry = ref _entryList[_views[at].Entry];
            var side = (int)_views[at].Info.X;
            var whole = entry.Dirty == TexelRect.Whole(side);
            var copied = new TexelSquares();
            // Where nothing moved as much as its shadow shows, what was drawn of it stays; in a plain shadow also until its turn comes.
            var isLeft = entry.Movers == entry.MoversDrawn || (_views[at].IsPlain && entry.MoversDrawn != NotDrawn && _frame % PlainTurns != _views[at].Turn);
            var isAsDrawn = isLeft && entry.Dirty.IsEmpty && entry.Rows.IsEmpty;
            if (!whole && !entry.Rows.IsEmpty)
            {
                StillPieces.Add(new ShadowPiece(at, entry.Rows));
                copied.Mark(entry.Rows, side);
            }
            entry.Rows = TexelRect.Empty;
            if (!entry.Dirty.IsEmpty)
            {
                StillPieces.Add(new ShadowPiece(at, entry.Dirty));
                copied.Mark(entry.Dirty, side);
            }
            if (isAsDrawn) entry.Marked = entry.MarkedBefore;
            else
            {
                if (entry.Marked.Round(side) is { IsEmpty: false } round) MoverPieces.Add(new ShadowPiece(at, round));
                copied.Mark(entry.Marked);
                copied.Mark(entry.MarkedBefore);
                entry.MoversDrawn = entry.Movers;
            }
            copied.AddTo(CopyPieces, at, side, MostCopyPieces - CopyPieces.Count);
            _views[at].Moves = !entry.Marked.IsEmpty;
            entry.Dirty = TexelRect.Empty;
            entry.Drawn = true;
        }
    }

    /// <summary>A number for how a caster stands in a view, the same while no part of it moves by more than a step that its shadow does not show.</summary>
    private static long StandingOf(in ShadowView view, int slot, in GpuInstance instance)
    {
        var middle = new Vector3(instance.Sphere.X, instance.Sphere.Y, instance.Sphere.Z);
        var nearest = view.Perspective ? MathF.Max(Vector3.Dot(middle - view.Place, view.Axis) - instance.Sphere.W, view.Near) : 1;
        var steps = StepsInTexel / (view.Info.Y * nearest);
        // What turns or grows moves its corners by as much more as they are far from its middle.
        var turned = steps * instance.Sphere.W / MathF.Max(instance.Scale, LeastDistance);
        return HashCode.Combine(slot, instance.Mesh, instance.Material, Stepped(instance.WorldX, turned), Stepped(instance.WorldY, turned), Stepped(instance.WorldZ, turned),
            Stepped(instance.Sphere, steps));

        static int Stepped(Vector4 row, float steps) => HashCode.Combine((int)MathF.Round(row.X * steps), (int)MathF.Round(row.Y * steps), (int)MathF.Round(row.Z * steps));
    }

    /// <summary>The texels of a view's window that a sphere covers; empty where the view does not see it, or is not drawn.</summary>
    public TexelRect PlaceIn(int view, Vector4 sphere) =>
        _views[view].Waits || Behind(_views[view], sphere) ? TexelRect.Empty : RectOf(_views[view], sphere, (int)_views[view].Info.X);

    /// <summary>How the glass drawn for a view looked when it was, nought for none: for who draws it to keep.</summary>
    public ref int GlassDrawnIn(int view) => ref _entryList[_views[view].Entry].GlassDrawn;

    /// <summary>Says where in a view's window glass colours its light, so that nobody looks for glass beside that.</summary>
    public void SetGlass(int view, TexelRect where) => _views[view].Glass = where;

    /// <summary>A box as a sun sees it: how far across, up and along its light the middle is, and how far from there the box reaches. All views of a sun look the
    /// same way, or nearly all, so that it is worked out once for them.</summary>
    private struct BoxInSun
    {
        private Vector3 _way;
        public Vector3 Middle { get; private set; }
        public Vector3 Half { get; private set; }

        [System.Diagnostics.CodeAnalysis.UnscopedRef]
        public ref readonly BoxInSun Of(in ShadowView view, in PlacedBox box)
        {
            if (_way == view.Axis) return ref this;
            _way = view.Axis;
            Middle = Turned(box.Middle, view);
            Half = Vector3.Abs(Turned(box.Across, view)) + Vector3.Abs(Turned(box.Up, view)) + Vector3.Abs(Turned(box.Along, view));
            return ref this;
        }

        private static Vector3 Turned(Vector3 what, in ShadowView view) => new(Vector3.Dot(what, view.Right), Vector3.Dot(what, view.Up), Vector3.Dot(what, view.Axis));
    }

    /// <summary>The texels of a sun's view that a box covers, a texel more round; none where it is outside.</summary>
    private static TexelRect RectOf(in ShadowView view, in BoxInSun box, int side)
    {
        if (box.Middle.Z - box.Half.Z > view.Info.W || box.Middle.Z + box.Half.Z < view.Info.Z) return TexelRect.Empty;
        var (across, up) = (box.Middle.X / view.Texel - view.OriginX, box.Middle.Y / view.Texel - view.OriginY);
        var (wide, high) = (box.Half.X / view.Texel, box.Half.Y / view.Texel);
        var middle = side * 0.5f;
        return new TexelRect((int)MathF.Floor(middle + across - wide) - 1, (int)MathF.Floor(middle - up - high) - 1, (int)MathF.Ceiling(middle + across + wide) + 1,
            (int)MathF.Ceiling(middle - up + high) + 1).Within(side);
    }

    /// <summary>Whether a sphere is wholly behind an area light, where it hides nothing from it.</summary>
    private static bool Behind(in ShadowView view, Vector4 sphere) =>
        Vector3.Dot(new Vector3(sphere.X, sphere.Y, sphere.Z) - view.Place, view.Facing) < -sphere.W;

    /// <summary>The texels of a view's window a sphere covers, a texel more round; none where it is outside.</summary>
    private static TexelRect RectOf(in ShadowView view, Vector4 sphere, int side)
    {
        var centre = new Vector3(sphere.X, sphere.Y, sphere.Z);
        float u, v, half;
        if (view.Perspective)
        {
            var offset = centre - view.Place;
            if (offset.LengthSquared() > (view.Info.W + sphere.W) * (view.Info.W + sphere.W)) return TexelRect.Empty;
            var ahead = Vector3.Dot(offset, view.Axis);
            if (ahead + sphere.W <= 0) return TexelRect.Empty;
            if (ahead - sphere.W <= view.Near) return TexelRect.Whole(side);
            var clip = Vector4.Transform(new Vector4(centre, 1), view.Lookup);
            (u, v, half) = (clip.X / clip.W, clip.Y / clip.W, sphere.W * view.Scale / (ahead - sphere.W));
        }
        else
        {
            var along = Vector3.Dot(centre, view.Axis);
            if (along - sphere.W > view.Info.W || along + sphere.W < view.Info.Z) return TexelRect.Empty;
            u = Vector3.Dot(centre, view.Right) / view.Texel - view.OriginX + side * 0.5f;
            v = side * 0.5f - (Vector3.Dot(centre, view.Up) / view.Texel - view.OriginY);
            half = sphere.W / view.Texel;
        }
        return new TexelRect((int)MathF.Floor(u - half) - 1, (int)MathF.Floor(v - half) - 1, (int)MathF.Ceiling(u + half) + 1,
            (int)MathF.Ceiling(v + half) + 1).Within(side);
    }

    /// <summary>Where a box shows in a lamp's view, within where the sphere round it does.</summary>
    private static TexelRect RectOf(in ShadowView view, in PlacedBox box, TexelRect round)
    {
        if (round.IsEmpty) return round;
        var middle = Vector4.Transform(new Vector4(box.Middle, 1), view.Lookup);
        var (across, up, along) = (Vector4.Transform(new Vector4(box.Across, 0), view.Lookup), Vector4.Transform(new Vector4(box.Up, 0), view.Lookup), Vector4.Transform(new Vector4(box.Along, 0), view.Lookup));
        var half = Vector4.Abs(across) + Vector4.Abs(up) + Vector4.Abs(along);
        if (middle.W - half.W <= view.Near) return round;
        var (low, high) = (new Vector4(float.MaxValue), new Vector4(float.MinValue));
        for (var corner = 0; corner < BoxCorners; corner++)
        {
            var at = middle + ((corner & 1) != 0 ? across : -across) + ((corner & 2) != 0 ? up : -up) + ((corner & 4) != 0 ? along : -along);
            (low, high) = (Vector4.Min(low, at / at.W), Vector4.Max(high, at / at.W));
        }
        return round.Shared(new TexelRect((int)MathF.Floor(low.X) - 1, (int)MathF.Floor(low.Y) - 1, (int)MathF.Ceiling(high.X) + 1, (int)MathF.Ceiling(high.Y) + 1));
    }

    /// <summary>From a window's clip space to its texels: x across from the left, y down from the top, depth kept.</summary>
    private static Matrix4x4 ToTexels(float side) => new(side * 0.5f, 0, 0, 0, 0, -side * 0.5f, 0, 0, 0, 0, 1, 0, side * 0.5f, side * 0.5f, 0, 1);

    private static int Modulo(int value, int side) => ((value % side) + side) % side;

    /// <summary>The atlas rectangles a piece of a window is kept in: its tile's, wrapped round where the window is, one
    /// to four of them, each with the part of the window it holds.</summary>
    public static int Wrapped(in ShadowView view, TexelRect rect, Span<(TexelRect Window, TexelRect Atlas)> into)
    {
        var side = (int)view.Info.X;
        var (phaseX, phaseY) = ((int)view.Tile.Z, (int)view.Tile.W);
        Span<(int From, int To, int Stored)> columns = stackalloc (int, int, int)[2];
        Span<(int From, int To, int Stored)> rows = stackalloc (int, int, int)[2];
        var columnCount = Split(rect.Left, rect.Right, phaseX, side, columns);
        var rowCount = Split(rect.Top, rect.Bottom, phaseY, side, rows);
        var count = 0;
        for (var row = 0; row < rowCount; row++)
            for (var column = 0; column < columnCount; column++)
            {
                var (from, to, stored) = columns[column];
                var (top, bottom, storedRow) = rows[row];
                into[count++] = (new TexelRect(from, top, to, bottom),
                    new TexelRect((int)view.Tile.X + stored, (int)view.Tile.Y + storedRow, (int)view.Tile.X + stored + to - from, (int)view.Tile.Y + storedRow + bottom - top));
            }
        return count;
    }

    private static int Split(int from, int to, int phase, int side, Span<(int From, int To, int Stored)> into)
    {
        var start = (from + phase) % side;
        var length = to - from;
        if (start + length <= side)
        {
            into[0] = (from, to, start);
            return 1;
        }
        var first = side - start;
        into[0] = (from, from + first, start);
        into[1] = (from + first, to, 0);
        return 2;
    }
}
