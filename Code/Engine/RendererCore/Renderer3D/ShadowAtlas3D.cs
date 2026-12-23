// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>The atlas's tiles, square and a power of two across, taken and given back as a quadtree: a tile is split
/// into four to make a smaller one, and four free beside each other are one again.</summary>
internal sealed class ShadowTiles
{
    /// <summary>The fewest tiles across the atlas's smallest is a part of, and the fewest texels it has.</summary>
    private const int SmallestPart = 64, SmallestSide = 16;

    private readonly List<(int X, int Y)>[] _free;

    public ShadowTiles(int side)
    {
        Side = side;
        Unit = Math.Max(side / SmallestPart, SmallestSide);
        Top = System.Numerics.BitOperations.Log2((uint)(side / Unit));
        _free = new List<(int X, int Y)>[Top + 1];
        for (var level = 0; level <= Top; level++) _free[level] = new List<(int X, int Y)>(16);
        _free[Top].Add((0, 0));
    }

    public int Side { get; }
    /// <summary>The smallest tile's side; a tile of level n is this times two to the n across.</summary>
    public int Unit { get; }
    /// <summary>The level of the whole atlas.</summary>
    public int Top { get; }

    public int SideOf(int level) => Unit << level;

    /// <summary>The level whose tiles are <paramref name="texels"/> across, or the nearest there is.</summary>
    public int LevelOf(int texels) => Math.Clamp(System.Numerics.BitOperations.Log2((uint)Math.Max(texels / Unit, 1)), 0, Top);

    public bool TryTake(int level, out (int X, int Y) at)
    {
        for (var from = level; from <= Top; from++)
        {
            var list = _free[from];
            if (list.Count == 0) continue;
            var block = list[^1];
            list.RemoveAt(list.Count - 1);
            while (from > level)
            {
                from--;
                var half = Unit << from;
                _free[from].Add((block.X + half, block.Y + half));
                _free[from].Add((block.X, block.Y + half));
                _free[from].Add((block.X + half, block.Y));
            }
            at = block;
            return true;
        }
        at = default;
        return false;
    }

    public void Give(int level, (int X, int Y) at)
    {
        while (level < Top)
        {
            var side = Unit << level;
            var parent = (X: at.X / (side * 2) * side * 2, Y: at.Y / (side * 2) * side * 2);
            var list = _free[level];
            var found = 0;
            for (var corner = 0; corner < 4; corner++)
            {
                var buddy = (parent.X + (corner & 1) * side, parent.Y + (corner >> 1) * side);
                if (buddy != at && list.Contains(buddy)) found++;
            }
            if (found < 3) break;
            for (var corner = 0; corner < 4; corner++)
            {
                var buddy = (parent.X + (corner & 1) * side, parent.Y + (corner >> 1) * side);
                if (buddy != at) list.Remove(buddy);
            }
            at = parent;
            level++;
        }
        _free[level].Add(at);
    }
}

/// <summary>A rectangle of a view's window, in its texels: left and top in, right and bottom out.</summary>
internal readonly record struct TexelRect(int Left, int Top, int Right, int Bottom)
{
    public static readonly TexelRect Empty = new(0, 0, 0, 0);
    public bool IsEmpty => Right <= Left || Bottom <= Top;
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public static TexelRect Whole(int side) => new(0, 0, side, side);

    public TexelRect Union(TexelRect other) => IsEmpty ? other : other.IsEmpty ? this
        : new(Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));

    public TexelRect Within(int side) => new(Math.Max(Left, 0), Math.Max(Top, 0), Math.Min(Right, side), Math.Min(Bottom, side));
}

/// <summary>Which instances have stood still long enough that their shadows are kept in the still atlas, drawn again
/// only where one of them changes, and which move and are drawn every frame over a copy of it: as a bit for each
/// instance for the GPU, and the spheres where the still ones changed this frame.</summary>
internal sealed class ShadowCasters
{
    /// <summary>How many frames an instance stands still before its shadow is kept.</summary>
    public const int StillAfterFrames = 30;

    private bool[] _moving = new bool[1024];
    private Vector4[] _stillSpheres = new Vector4[1024];
    private uint[] _bits = new uint[32];
    private int _layout = -1;
    /// <summary>The scene's frame these were last brought up to: a view may draw fewer frames than the scene has.</summary>
    private long _frame;
    private readonly List<int> _moved = [], _restyled = [];

    /// <summary>The slots moving now.</summary>
    public List<int> Moving { get; } = new(256);
    /// <summary>Where a still instance's shadow changed this frame: it came, went, or started or stopped moving.</summary>
    public List<Vector4> Changed { get; } = new(256);
    /// <summary>Whether every still shadow must be drawn again: the instances were laid out anew.</summary>
    public bool AllChanged { get; private set; }
    public bool BitsChanged { get; private set; }
    // The still round tests one bit per instance. The moving round walks only the
    // listed slots, even when the atlas is split into many jobs.
    public int UploadWords => Words + 1 + Moving.Count;
    private uint[] _upload = [];
    public ReadOnlySpan<uint> Pack()
    {
        if (_upload.Length < UploadWords) Array.Resize(ref _upload, Math.Max(UploadWords, _upload.Length * 2));
        _upload[0] = (uint)Words + 1;
        _bits.AsSpan(0, Words).CopyTo(_upload.AsSpan(1));
        for (var i = 0; i < Moving.Count; i++) _upload[Words + 1 + i] = (uint)Moving[i];
        return _upload.AsSpan(0, UploadWords);
    }
    public int Words { get; private set; }

    public void Update(GpuScene scene)
    {
        Changed.Clear();
        AllChanged = false;
        BitsChanged = false;
        var count = scene.Count;
        Words = Math.Max(SlotBits.IntsFor(count), 1);
        if (count > _moving.Length || Words > _bits.Length)
        {
            var size = Math.Max(count, _moving.Length * 2);
            Array.Resize(ref _moving, size);
            Array.Resize(ref _stillSpheres, size);
            Array.Resize(ref _bits, Math.Max(SlotBits.IntsFor(size), Words));
        }
        var frame = scene.Frame;
        var since = _frame;
        _frame = frame;
        if (scene.Layout != _layout)
        {
            _layout = scene.Layout;
            AllChanged = true;
            BitsChanged = true;
            Moving.Clear();
            Array.Clear(_bits);
            for (var slot = 0; slot < count; slot++)
            {
                var moving = frame - scene.ChangedFrame(slot) < StillAfterFrames;
                _moving[slot] = moving;
                _stillSpheres[slot] = moving ? default : scene.Instances[slot].Sphere;
                if (!moving) continue;
                Moving.Add(slot);
                _bits.Set(slot, true);
            }
            return;
        }
        scene.ChangedSince(since, _moved, _restyled);
        foreach (var slot in _moved) Start(slot, count);
        // A still caster shown, hidden or restyled in place: its shadow drawn again where it stands.
        foreach (var slot in _restyled)
            if (slot < count && !_moving[slot] && scene.Instances[slot].Sphere.W > 0) Changed.Add(scene.Instances[slot].Sphere);
        for (var at = Moving.Count - 1; at >= 0; at--)
        {
            var slot = Moving[at];
            if (slot < count && frame - scene.ChangedFrame(slot) < StillAfterFrames) continue;
            Moving[at] = Moving[^1];
            Moving.RemoveAt(Moving.Count - 1);
            if (slot >= count) continue;
            _moving[slot] = false;
            _bits.Set(slot, false);
            BitsChanged = true;
            var sphere = scene.Instances[slot].Sphere;
            _stillSpheres[slot] = sphere;
            if (sphere.W > 0) Changed.Add(sphere);
        }
    }

    private void Start(int slot, int count)
    {
        if (slot >= count || _moving[slot]) return;
        _moving[slot] = true;
        _bits.Set(slot, true);
        BitsChanged = true;
        Moving.Add(slot);
        if (_stillSpheres[slot].W > 0) Changed.Add(_stillSpheres[slot]);
        _stillSpheres[slot] = default;
    }
}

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

/// <summary>What a light asks of the atlas, gathered with the lights.</summary>
internal struct ShadowRequest
{
    public EntityId Light;
    public bool Sun;
    /// <summary>Its record among the suns or the binned lights, before they are sorted.</summary>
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
    private const int CubeFaces = 6;
    /// <summary>The texels round a lamp's face its view is widened by, so that a filter at its edge reads its own.</summary>
    private const int MostBorder = 8;
    /// <summary>The part of the atlas the lamps' tiles are made larger to fill, the rest being the suns', and how many
    /// times a tile's side is doubled for that at most.</summary>
    private const float LampsShare = 0.5f;
    private const int MostDoublings = 2;
    /// <summary>A lamp's tile when many share the atlas, as a part of its side: a cube's face and a spot's one view.</summary>
    private const int FacePart = 16, SpotPart = 8;
    /// <summary>How far off a lamp is, as its range over its distance, for its tile to be a half and a quarter of that
    /// side; one farther still takes an eighth.</summary>
    private const float HalfTileShare = 1, QuarterTileShare = 0.4f, EighthTileShare = 0.15f;
    /// <summary>A range or a distance is never taken to be less, in metres.</summary>
    private const float LeastDistance = 1e-3f;
    private const float LogShare = 0.75f;
    /// <summary>A sun's cascades reach this far behind their window toward the light at least, as many times its radius.</summary>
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
        public TexelRect Moved, MovedBefore, Dirty, Rows;
    }

    private sealed class SunState
    {
        public float Near, Far;
        public long Used;
        public readonly float[] Radii = new float[4], Lows = new float[4], Highs = new float[4];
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
    public int ViewCount { get; private set; }
    /// <summary>The lamps the camera sees that ask for a shadow and got none: past the most, or past what the views hold.</summary>
    public int LampsWithout { get; private set; }
    public ReadOnlySpan<ShadowView> Views => _views.AsSpan(0, ViewCount);
    /// <summary>What to clear and draw again in the still atlas, and what to copy from it into the one the lit passes read.</summary>
    public List<ShadowPiece> StillPieces { get; } = new(64);
    public List<ShadowPiece> CopyPieces { get; } = new(64);
    /// <summary>Where the casters that move are drawn this frame.</summary>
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
        Span<Vector4> planes = stackalloc Vector4[CameraView3D.FrustumPlanes];
        CameraView3D.Planes(camera.PlainViewProjection, planes);
        var lamps = 0;
        for (var at = 0; at < requests.Length; at++)
        {
            ref readonly var request = ref requests[at];
            if (request.Sun)
            {
                PlanSun(request, lights, camera, cameraNear, seenNear, seenFar);
                continue;
            }
            if (lamps >= _scores.Length) continue;
            var score = Coverage(request, camera, planes);
            if (score <= 0) continue;
            _scores[lamps] = -score;
            _order[lamps++] = at;
        }
        Array.Sort(_scores, _order, 0, lamps);
        LampsWithout = Math.Max(lamps - mostLamps, 0);
        lamps = Math.Min(lamps, mostLamps);
        var doublings = Doublings(requests, _order.AsSpan(0, lamps), camera);
        (_wasShort, _short) = (_short, false);
        for (var at = 0; at < lamps; at++)
        {
            var views = ViewCount;
            PlanLamp(requests[_order[at]], lights, camera, planes, doublings);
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
    private int Doublings(ReadOnlySpan<ShadowRequest> requests, ReadOnlySpan<int> lamps, in CameraView3D camera)
    {
        var texels = 0f;
        foreach (var lamp in lamps)
        {
            float side = LeastTileSide(requests[lamp], camera);
            texels += side * side * (requests[lamp].Kind == LightList.KindSpot ? 1 : CubeFaces);
        }
        if (texels == 0) return 0;
        var room = (float)_tiles.Side * _tiles.Side * LampsShare / texels;
        // Doubling a side takes four times the room.
        return Math.Clamp((int)MathF.Floor(MathF.Log2(room) / 2), 0, MostDoublings);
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

    private void PlanSun(in ShadowRequest request, LightList lights, in CameraView3D camera, float cameraNear, float seenNear, float seenFar)
    {
        var settings = request.Settings;
        var count = Math.Clamp(settings.Cascades, 1, _mostSunCascades);
        if (ViewCount + count > MostViews) return;
        var side = count == 1 ? _tiles.Side / 2 : _tiles.Side / 4;
        var reach = MathF.Max(settings.MaxDistance, cameraNear * 2);
        var near = cameraNear;
        var far = reach;
        if (seenFar > seenNear && seenFar > 0)
        {
            near = Math.Clamp(seenNear, cameraNear, reach * 0.5f);
            far = Math.Clamp(seenFar, near * 2, reach);
        }
        // Quarter octaves, the far only shrinking once well inside, so the cascades keep still as the camera does.
        near = MathF.Pow(2, MathF.Floor(MathF.Log2(near) * 4) / 4);
        far = MathF.Pow(2, MathF.Ceiling(MathF.Log2(far) * 4) / 4);
        if (!_suns.TryGetValue(request.Light, out var state)) _suns[request.Light] = state = new SunState();
        if (state.Far > 0 && far <= state.Far && far >= state.Far * ShrinkBelow && near >= state.Near) (near, far) = (state.Near, state.Far);
        (state.Near, state.Far, state.Used) = (near, far, _frame);
        var way = Vector3.Normalize(request.Forward);
        var up0 = Axes.Beside(way);
        var right = Vector3.Normalize(Vector3.Cross(up0, -way));
        var up = Vector3.Cross(-way, right);
        // The camera's half width and height a unit away (a perspective one's) or anywhere (an orthographic one's), to
        // the farther edge of an off-axis one, so that the slices hold its corners.
        var projection = camera.Projection;
        var (tanX, tanY) = ((1 + MathF.Abs(projection.M31)) / projection.M11, (1 + MathF.Abs(projection.M32)) / projection.M22);
        var first = ViewCount;
        for (var cascade = 0; cascade < count; cascade++)
        {
            var low = Split(near, far, cascade, count);
            var high = Split(near, far, cascade + 1, count);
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
            var centre = camera.Eye + camera.Forward * middle;
            // Its depth: from far enough toward the light to hold what casts into it, in steps of its radius, kept while
            // what it must hold is inside.
            var along = Vector3.Dot(centre, way);
            var wantedLow = along - radius - MathF.Max(ReachBehind * radius, radius);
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
            if (entry < 0) return;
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
            view.Detail = 1 / (texel * ErrorTexels);
            view.Entry = entry;
            (view.Right, view.Up, view.Texel, view.OriginX, view.OriginY) = (right, up, texel, originX, originY);
            view.Place = Vector3.Zero;
            view.Axis = way;
            view.Near = depthLow;
        }
        var record = lights.Record(true, request.Index);
        var size = MathF.Tan(MathF.Max(request.AngularSize, 0) * 0.5f);
        record.Put(LightTexel.Soft, new Vector4(reach, MathF.Max(settings.Blur, 0), size, ContactOf(settings)));
        record.Put(LightTexel.Shadow, new Vector4(first, ViewCount - first, settings.Bias, settings.NormalBias));
    }

    /// <summary>Where the split between cascades <paramref name="at"/> - 1 and <paramref name="at"/> is: mostly as far
    /// again each time, a quarter evenly.</summary>
    private static float Split(float near, float far, int at, int count)
    {
        var share = (float)at / count;
        var even = near + (far - near) * share;
        var spread = near * MathF.Pow(far / near, share);
        return even + (spread - even) * LogShare;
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
                if (!entry.Moved.IsEmpty)
                {
                    var old = entry.Moved;
                    entry.Moved = new TexelRect(old.Left - across, old.Top + down, old.Right - across, old.Bottom + down).Within(side);
                }
            }
        }
        entry.OriginX = originX;
        entry.OriginY = originY;
    }

    private void PlanLamp(in ShadowRequest request, LightList lights, in CameraView3D camera, ReadOnlySpan<Vector4> planes, int doublings)
    {
        var settings = request.Settings;
        var spot = request.Kind == LightList.KindSpot;
        var faces = spot ? 1 : CubeFaces;
        if (ViewCount + faces > MostViews) return;
        var range = MathF.Max(request.Range, LeastDistance);
        var wanted = LeastTileSide(request, camera) << doublings;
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
            var border = Math.Min(MostBorder, side / 8);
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
            (view.Place, view.Axis, view.Scale, view.Near) = (request.Place, axis, side / (2 * widened), near);
        }
        var record = lights.Record(false, request.Index);
        var coneTangent = ((ReadOnlySpan<float>)record).Get(LightTexel.Soft).X;
        record.Put(LightTexel.Soft, coneTangent, MathF.Max(settings.Blur, 0), MathF.Max(request.Radius, 0), ContactOf(settings));
        record.Put(LightTexel.Shadow, new Vector4(first, ViewCount - first, settings.Bias, settings.NormalBias));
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
    /// move are now and were last frame.</summary>
    private void MarkChanges(ShadowCasters casters, GpuScene scene)
    {
        for (var at = 0; at < ViewCount; at++)
        {
            ref var view = ref _views[at];
            ref var entry = ref _entryList[view.Entry];
            var side = (int)view.Info.X;
            if (!entry.Drawn || casters.AllChanged) entry.Dirty = TexelRect.Whole(side);
            else foreach (var sphere in casters.Changed) entry.Dirty = entry.Dirty.Union(RectOf(view, sphere, side));
            entry.MovedBefore = entry.Moved;
            entry.Moved = TexelRect.Empty;
        }
        foreach (var slot in casters.Moving)
        {
            ref readonly var instance = ref scene.Instances[slot];
            if ((instance.Flags & (uint)InstanceFlags.CastsShadow) == 0 || instance.Layers == 0 || instance.Sphere.W <= 0) continue;
            for (var at = 0; at < ViewCount; at++)
            {
                if (Behind(_views[at], instance.Sphere)) continue;
                ref var entry = ref _entryList[_views[at].Entry];
                entry.Moved = entry.Moved.Union(RectOf(_views[at], instance.Sphere, (int)_views[at].Info.X));
            }
        }
        for (var at = 0; at < ViewCount; at++)
        {
            ref var entry = ref _entryList[_views[at].Entry];
            var whole = entry.Dirty == TexelRect.Whole((int)_views[at].Info.X);
            if (!whole && !entry.Rows.IsEmpty)
            {
                StillPieces.Add(new ShadowPiece(at, entry.Rows));
                CopyPieces.Add(new ShadowPiece(at, entry.Rows));
            }
            entry.Rows = TexelRect.Empty;
            if (!entry.Dirty.IsEmpty)
            {
                StillPieces.Add(new ShadowPiece(at, entry.Dirty));
                CopyPieces.Add(new ShadowPiece(at, entry.Dirty));
            }
            var copied = entry.Moved.Union(entry.MovedBefore);
            if (!whole && !copied.IsEmpty) CopyPieces.Add(new ShadowPiece(at, copied));
            _views[at].Moves = !entry.Moved.IsEmpty;
            if (_views[at].Moves) MoverPieces.Add(new ShadowPiece(at, entry.Moved));
            entry.Dirty = TexelRect.Empty;
            entry.Drawn = true;
        }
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
