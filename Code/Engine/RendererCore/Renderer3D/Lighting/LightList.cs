// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The frame's lights as the lit passes read them: eight texels a light in a texture of floats (lights.fxs
/// lists them), the suns first, then every point, spot and area light the camera can be lit by, sorted by how far
/// along the view each is, for the bins; and each of those lights' spheres for the binning passes. Intensities are
/// made physical here: lux for the sun, candela for points and spots, nits for areas. Nothing is allocated once the
/// lists are as long as the most lights a frame has had.</summary>
internal sealed class LightList : IDisposable
{
    public const int TexelsPerLight = 8, LightsPerRow = 512;
    /// <summary>The most binned lights a frame lights with: the nearest are kept.</summary>
    public const int MostBinned = 4096;
    private const int FloatsPerTexel = TexelRecords.FloatsPerTexel, FloatsPerLight = TexelsPerLight * FloatsPerTexel;
    private const int FirstCapacity = 64;
    private const float NoPicture = -1, SharpestCone = 10000, FourPi = 4 * MathF.PI;
    internal const uint KindSun = 0, KindPoint = 1, KindSpot = 2, KindRectangle = 3, KindDisc = 4, KindTube = 5;
    public const uint HasAreas = 1, HasProfiles = 2, HasCookies = 4, HasShadows = 16, HasProbes = 64;
    /// <summary>Those few frames have, which the shading has a pass without.</summary>
    public const uint Extras = HasAreas | HasProfiles | HasCookies | HasProbes;
    /// <summary>What a flag of <see cref="Extras"/> is multiplied by among <see cref="MaterialFeatures"/>.</summary>
    public const uint ExtraOfFlag = 1 << 24;
    private const uint KindProbe = 6;
    /// <summary>The index of a lamp turned down to nothing: it lights nothing and has no record. Its shadow still asks for its place in the atlas,
    /// so that no other's changes as it is turned on.</summary>
    internal const int LeftOut = -1;

    private readonly Device _device;
    private readonly ResourceManager _resources;
    private readonly MaterialTable _materials;
    private readonly ProfileAtlas _profiles;
    private float[] _suns = new float[FloatsPerLight * 4];
    private float[] _binned = new float[FloatsPerLight * FirstCapacity];
    private float[] _texels = new float[FloatsPerLight * FirstCapacity];
    private Vector4[] _spheres = new Vector4[FirstCapacity];
    private Vector4[] _sortedSpheres = new Vector4[FirstCapacity];
    private float[] _depths = new float[FirstCapacity];
    private int[] _order = new int[FirstCapacity];
    private readonly NearestFew<int> _near = new(static places => $"Point, spot and area lights and reflection probes are limited to {places} per frame. Only the nearest are used.");
    private ShadowRequest[] _requests = new ShadowRequest[16];
    private int _rows, _lightRows = 1, _decalRows, _sphereCapacity = FirstCapacity, _requestCount;

    public LightList(Device device, ResourceManager resources, MaterialTable materials, LightingTables tables)
    {
        _device = device;
        _resources = resources;
        _materials = materials;
        _profiles = new ProfileAtlas(tables);
        Texture = MakeTexture(1);
        Spheres = device.CreateBuffer(BufferKind.Storage, (nuint)(FirstCapacity * Marshal.SizeOf<Vector4>()), false, "3D light spheres");
    }

    public Texture Texture { get; private set; }
    public GpuBuffer Spheres { get; private set; }
    public int DirectionalCount { get; private set; }
    public int BinnedCount { get; private set; }
    public uint Flags { get; private set; }
    /// <summary>Whether a light of the frame shows dust in the air (its volumetric strength), for the fog to be worked out.</summary>
    public bool HasVolumetric { get; private set; }
    /// <summary>The farthest along the view a binned light reaches.</summary>
    public float Farthest { get; private set; }
    /// <summary>Whether the texture or the sphere buffer was made again this frame.</summary>
    public bool Remade { get; private set; }
    /// <summary>Whether the texture was made again this frame: what was kept in its rows is gone.</summary>
    public bool TextureRemade { get; private set; }
    /// <summary>The texture's row the box decals' rows begin at, past those kept for the lights (DecalList3D).</summary>
    public int DecalFirstRow => _lightRows;

    /// <summary>Rows past the lights' kept for the box decals, from the next <see cref="Upload"/> on.</summary>
    public void ReserveDecalRows(int rows) => _decalRows = rows;

    /// <summary>The lights <paramref name="other"/> gathered for this frame, with the shadows written into their records: a
    /// second eye's are its owner's.</summary>
    public void CopyFrom(LightList other)
    {
        (DirectionalCount, BinnedCount, Flags, HasVolumetric, Farthest) = (other.DirectionalCount, other.BinnedCount, other.Flags, other.HasVolumetric, other.Farthest);
        (Remade, TextureRemade, _requestCount) = (false, false, 0);
        if (_suns.Length < other._suns.Length) Array.Resize(ref _suns, other._suns.Length);
        if (_spheres.Length < other._spheres.Length) MakeRoom(other._spheres.Length);
        other._suns.AsSpan(0, DirectionalCount * FloatsPerLight).CopyTo(_suns);
        other._binned.AsSpan(0, BinnedCount * FloatsPerLight).CopyTo(_binned);
        other._spheres.AsSpan(0, BinnedCount).CopyTo(_spheres);
        other._depths.AsSpan(0, BinnedCount).CopyTo(_depths);
        other._order.AsSpan(0, BinnedCount).CopyTo(_order);
    }

    /// <summary>The lights of <paramref name="world"/> that light what <paramref name="camera"/> sees.</summary>
    public void Gather(GameWorld world, Transforms3D transforms, in CameraView3D camera, float alpha, SkyRenderer3D? sky = null, ProbeRenderer3D? probes = null, bool shadowsEnabled = true,
                       float headlampLux = 0)
    {
        DirectionalCount = 0;
        BinnedCount = 0;
        Flags = 0;
        HasVolumetric = false;
        Farthest = 0;
        Remade = false;
        TextureRemade = false;
        _requestCount = 0;
        var viewRow = ViewDepthRow(camera.View);
        foreach (var chunk in world.Entities.Query<Transform3D, DirectionalLight3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var lights = chunk.Column<DirectionalLight3D>(1);
            var shadows = chunk.Optional<Shadow3D>();
            var entities = chunk.Entities;
            for (var row = 0; row < lights.Length; row++)
            {
                if (!transforms.TryResolve(entities[row], places[row], alpha, out var at)) continue;
                ref readonly var light = ref lights[row];
                var record = NextSun();
                // A sun or moon of the world's sky gives what the air lets through of its light.
                var colour = light.Color.LinearRgb * light.Illuminance * (sky is null ? Vector3.One : sky.Tint(light, at.Forward));
                record.Put(LightTexel.Way, at.Forward, KindSun);
                record.Put(LightTexel.Color, colour, light.Specular);
                record.Put(LightTexel.Shape, new Vector3(0, 0, MathF.Sin(MathF.Max(light.AngularSize, 0) * 0.5f)), NoPicture);
                // A sun or moon of the world's sky is shaded by its clouds: the shading reads this mark.
                record.Put(LightTexel.Up, sky is { Active: true } && light.Body != CelestialBody3D.None ? Vector3.UnitX : Vector3.Zero, Dust(light.Volumetric, light.FastMoving));
                if (shadowsEnabled && !shadows.IsEmpty && shadows[row].Enabled)
                    Ask(new ShadowRequest
                    {
                        Light = entities[row], Sun = true, ShowsDust = light.Volumetric > 0, Index = DirectionalCount - 1, Kind = KindSun, Place = at.Position, Forward = at.Forward,
                        AngularSize = light.AngularSize, Settings = shadows[row],
                    });
            }
        }
        foreach (var chunk in world.Entities.Query<Transform3D, PointLight3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var lights = chunk.Column<PointLight3D>(1);
            var shadows = chunk.Optional<Shadow3D>();
            var entities = chunk.Entities;
            for (var row = 0; row < lights.Length; row++)
            {
                if (!transforms.TryResolve(entities[row], places[row], alpha, out var at)) continue;
                ref readonly var light = ref lights[row];
                var fade = Fade(light.DistanceFade, light.DistanceFadeBegin, light.DistanceFadeLength, at.Position, camera.Eye);
                if (fade <= 0 || light.Range <= 0) continue;
                var (candela, band) = Candela(light.Intensity, light.Unit, light.Profile);
                var index = AddPointLike(at, KindPoint, light.Color.LinearRgb * (candela * fade), light.Range, light.Radius, light.Specular, band, light.Cookie,
                    Vector2.Zero, 0, Dust(light.Volumetric, light.FastMoving), viewRow);
                if (shadowsEnabled && !shadows.IsEmpty && shadows[row].Enabled)
                    AskLamp(entities[row], index, KindPoint, at, light.Range, light.Radius, 0, light.Volumetric > 0, shadows[row]);
            }
        }
        foreach (var chunk in world.Entities.Query<Transform3D, SpotLight3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var lights = chunk.Column<SpotLight3D>(1);
            var shadows = chunk.Optional<Shadow3D>();
            var entities = chunk.Entities;
            for (var row = 0; row < lights.Length; row++)
            {
                if (!transforms.TryResolve(entities[row], places[row], alpha, out var at)) continue;
                ref readonly var light = ref lights[row];
                var fade = Fade(light.DistanceFade, light.DistanceFadeBegin, light.DistanceFadeLength, at.Position, camera.Eye);
                if (fade <= 0 || light.Range <= 0) continue;
                var (candela, band) = Candela(light.Intensity, light.Unit, light.Profile);
                // Blender's spot: smoothly from the cone's edge over blend of the way in to the axis.
                var angle = Math.Clamp(light.Angle, Least.Size, MathF.PI * 0.5f - Least.Size);
                var outer = MathF.Cos(angle);
                var softening = (1 - outer) * Math.Clamp(light.Blend, 0, 1);
                var scale = softening > 1 / SharpestCone ? 1 / softening : SharpestCone;
                var index = AddPointLike(at, KindSpot, light.Color.LinearRgb * (candela * fade), light.Range, light.Radius, light.Specular, band, light.Cookie,
                    new Vector2(scale, -outer * scale), MathF.Tan(angle), Dust(light.Volumetric, light.FastMoving), viewRow);
                if (shadowsEnabled && !shadows.IsEmpty && shadows[row].Enabled)
                    AskLamp(entities[row], index, KindSpot, at, light.Range, light.Radius, MathF.Tan(angle), light.Volumetric > 0, shadows[row]);
            }
        }
        foreach (var chunk in world.Entities.Query<Transform3D, AreaLight3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var lights = chunk.Column<AreaLight3D>(1);
            var shadows = chunk.Optional<Shadow3D>();
            var entities = chunk.Entities;
            for (var row = 0; row < lights.Length; row++)
            {
                if (!transforms.TryResolve(entities[row], places[row], alpha, out var at)) continue;
                ref readonly var light = ref lights[row];
                var fade = Fade(light.DistanceFade, light.DistanceFadeBegin, light.DistanceFadeLength, at.Position, camera.Eye);
                if (fade <= 0 || light.Range <= 0) continue;
                var index = AddArea(at, light, fade, viewRow);
                if (shadowsEnabled && !shadows.IsEmpty && shadows[row].Enabled)
                    AskLamp(entities[row], index, light.Shape switch { AreaShape3D.Disc => KindDisc, AreaShape3D.Tube => KindTube, _ => KindRectangle }, at,
                        light.Range, 0.5f * MathF.Max(light.Width, light.Height), 0, light.Volumetric > 0, shadows[row]);
            }
        }
        if (headlampLux > 0 && !HasLights(world))
        {
            var record = NextSun();
            record.Put(LightTexel.Way, camera.Forward, KindSun);
            record.Put(LightTexel.Color, new Vector3(headlampLux), 1);
            record.Put(LightTexel.Shape, Vector3.Zero, NoPicture);
            record.Put(LightTexel.Up, Vector3.Zero, 0);
        }
        if (probes is not null)
            foreach (var probe in probes.Ready) AddProbe(probe, viewRow);
        if (BinnedCount > MostBinned) KeepNearest(camera.Eye);
    }

    /// <summary>The nearest binned lights alone, by where what they light begins, and the shadows those ask for.</summary>
    private void KeepNearest(Vector3 eye)
    {
        _near.Clear();
        for (var light = 0; light < BinnedCount; light++) _near.Add(light, Vector3.Distance(_spheres[light].AsVector3(), eye) - _spheres[light].W);
        var kept = _near.Take(MostBinned);
        for (var at = 0; at < kept.Length; at++)
        {
            Record(false, kept[at]).CopyTo(Record(false, at));
            (_spheres[at], _depths[at]) = (_spheres[kept[at]], _depths[kept[at]]);
        }
        BinnedCount = kept.Length;
        var requests = 0;
        foreach (var request in ShadowRequests)
            if (request.Sun || request.Index == LeftOut) _requests[requests++] = request;
            else if (kept.BinarySearch(request.Index) is >= 0 and var index) _requests[requests++] = request with { Index = index };
        _requestCount = requests;
    }

    /// <summary>Whether <paramref name="world"/> has a light anywhere, seen or not.</summary>
    private static bool HasLights(GameWorld world) =>
        Any<DirectionalLight3D>(world) || Any<PointLight3D>(world) || Any<SpotLight3D>(world) || Any<AreaLight3D>(world);

    private static bool Any<T>(GameWorld world) where T : unmanaged
    {
        foreach (var chunk in world.Entities.Query<T>())
            if (chunk.Length > 0) return true;
        return false;
    }

    /// <summary>Light <paramref name="index"/>'s record as the lights texture has it, the suns first: once uploaded.</summary>
    internal ReadOnlySpan<float> Uploaded(int index) => _texels.AsSpan(index * FloatsPerLight, FloatsPerLight);

    /// <summary>How many of <see cref="ShadowRequests"/> are suns'.</summary>
    internal int ShadowSuns
    {
        get
        {
            var suns = 0;
            foreach (ref readonly var request in ShadowRequests) suns += request.Sun ? 1 : 0;
            return suns;
        }
    }

    /// <summary>The shadows the frame's lights ask for, in the order they were gathered.</summary>
    internal ReadOnlySpan<ShadowRequest> ShadowRequests => _requests.AsSpan(0, _requestCount);

    /// <summary>A light's record before the lights are sorted, a sun's or a binned light's, by the index it was gathered
    /// with: where its shadow is written before <see cref="Upload"/>.</summary>
    internal Span<float> Record(bool sun, int index) => (sun ? _suns : _binned).AsSpan(index * FloatsPerLight, FloatsPerLight);

    /// <summary>A sun of the frame, by the index it was gathered with: the way its light goes, and its lux.</summary>
    internal (Vector3 Forward, Vector3 Lux) Sun(int index)
    {
        ReadOnlySpan<float> record = Record(true, index);
        return (record.Get(LightTexel.Way).AsVector3(), record.Get(LightTexel.Color).AsVector3());
    }

    /// <summary>A light of the frame casts a shadow.</summary>
    internal void MarkShadows() => Flags |= HasShadows;

    private void AskLamp(EntityId light, int index, uint kind, in Transform3D at, float range, float radius, float coneTangent, bool showsDust, in Shadow3D settings) =>
        Ask(new ShadowRequest
        {
            Light = light, ShowsDust = showsDust, Index = index, Kind = kind, Place = at.Position, Forward = at.Forward, Range = range, Radius = radius,
            ConeTangent = coneTangent, Settings = settings,
        });

    private void Ask(in ShadowRequest request)
    {
        if (_requestCount == _requests.Length) Array.Resize(ref _requests, _requests.Length * 2);
        _requests[_requestCount++] = request;
    }

    /// <summary>How far along the view a point is, as a row: dot(row.xyz, point) + row.w. The view looks down -z.</summary>
    public static Vector4 ViewDepthRow(in Matrix4x4 view) => new(-view.M13, -view.M23, -view.M33, -view.M43);

    private static float Fade(bool fades, float begin, float length, Vector3 place, Vector3 eye)
    {
        if (!fades) return 1;
        var distance = Vector3.Distance(place, eye);
        return length > 0 ? Math.Clamp(1 - (distance - begin) / length, 0, 1) : distance <= begin ? 1 : 0;
    }

    /// <summary>A point or spot light's candela at its brightest, and its profile's band in the atlas (-1 for none):
    /// lumens spread over the whole sphere, or over the solid angle its profile fills.</summary>
    private (float Candela, float Band) Candela(float intensity, LightUnit3D unit, Handle<IesProfile> profile)
    {
        var found = profile.IsNone ? null : _resources.Get(profile);
        var band = found is null ? NoPicture : _profiles.BandOf(found);
        if (band >= 0) Flags |= HasProfiles;
        if (unit == LightUnit3D.Candela) return (intensity, band);
        var spread = found is not null && found.SolidAngle > 0 ? found.SolidAngle : FourPi;
        return (intensity / spread, band);
    }

    private float CookieOf(Handle<Picture> cookie)
    {
        if (cookie.IsNone) return NoPicture;
        var code = _materials.CodeOf(cookie);
        if (code >= 0) Flags |= HasCookies;
        return code;
    }

    /// <summary>A point or spot light's record; its index, or <see cref="LeftOut"/>.</summary>
    private int AddPointLike(in Transform3D at, uint kind, Vector3 colour, float range, float radius, float specular, float band,
                             Handle<Picture> cookie, Vector2 cone, float coneTangent, float volumetric, Vector4 viewRow)
    {
        if (colour == Vector3.Zero) return LeftOut;
        var (middle, reach) = kind == KindSpot ? SphereOfCone(at.Position, at.Forward, MathF.Atan(coneTangent), range) : (at.Position, range);
        var record = NextBinned(middle, reach, viewRow);
        record.Put(LightTexel.Place, at.Position, range);
        record.Put(LightTexel.Way, at.Forward, kind);
        record.Put(LightTexel.Color, colour, specular);
        record.Put(LightTexel.Shape, new Vector3(cone.X, cone.Y, MathF.Max(radius, 0)), band);
        record.Put(LightTexel.Right, at.Right, CookieOf(cookie));
        record.Put(LightTexel.Up, Vector3.Transform(Vector3.UnitY, at.Rotation), volumetric);
        record.Put(LightTexel.Soft, new Vector3(coneTangent, 0, 0), 0);
        return BinnedCount - 1;
    }

    /// <summary>A reflection probe whose light is in the atlas: a binned light of a kind of its own, its box and slot in its texels
    /// (probe-ambient.fxs lays them out), reaching as far as its box's corner.</summary>
    private void AddProbe(in ProbeRecord probe, Vector4 viewRow)
    {
        var reach = probe.HalfSize.Length();
        var record = NextBinned(probe.Middle, reach, viewRow);
        Flags |= HasProbes;
        record.Put(LightTexel.Place, probe.Middle, reach);
        record.Put(LightTexel.Way, Vector3.Zero, KindProbe);
        record.Put(LightTexel.Color, probe.CapturedFrom, probe.Slot);
        record.Put(LightTexel.Shape, probe.HalfSize, probe.BlendDistance);
        record.Put(LightTexel.Right, new Vector3(probe.Intensity), probe.BendsToBox ? 1 : 0);
        record.Put(LightTexel.Up, new Vector3(probe.Rank, 0, 0), 0);
        record.Put(LightTexel.Soft, Vector3.Zero, 0);
    }

    /// <summary>An area light, its face's nits from lumens spread evenly over it (π times its area), or as given; its index, or <see cref="LeftOut"/>.</summary>
    private int AddArea(in Transform3D at, in AreaLight3D light, float fade, Vector4 viewRow)
    {
        var (width, height) = (MathF.Max(light.Width, Least.Size), MathF.Max(light.Height, Least.Size));
        var (kind, area) = light.Shape switch
        {
            AreaShape3D.Disc => (KindDisc, MathF.PI * width * height * 0.25f),
            // A tube gives out light all round: its side is π times its width round, as long as it is.
            AreaShape3D.Tube => (KindTube, MathF.PI * height * width),
            _ => (KindRectangle, width * height),
        };
        var nits = light.Unit == LightUnit3D.Nits ? light.Intensity : light.Intensity / (MathF.PI * area);
        var (colour, dust) = (light.Color.LinearRgb * (nits * fade), Dust(light.Volumetric, light.FastMoving));
        if (colour == Vector3.Zero) return LeftOut;
        var record = NextBinned(at.Position, light.Range, viewRow);
        Flags |= HasAreas;
        record.Put(LightTexel.Place, at.Position, light.Range);
        record.Put(LightTexel.Way, at.Forward, kind);
        record.Put(LightTexel.Color, colour, light.Specular);
        record.Put(LightTexel.Shape, new Vector3(0, 0, kind == KindTube ? height * 0.5f : 0), NoPicture);
        record.Put(LightTexel.Right, at.Right * (width * 0.5f), CookieOf(light.Cookie));
        record.Put(LightTexel.Up, Vector3.Transform(Vector3.UnitY, at.Rotation) * (height * 0.5f), dust);
        record.Put(LightTexel.Soft, Vector3.Zero, 0);
        return BinnedCount - 1;
    }

    /// <summary>A light's dust as its record keeps it: its volumetric strength, or for a light that moves fast that plus one,
    /// negated (fog-inject.fxs).</summary>
    private float Dust(float volumetric, bool fastMoving)
    {
        var dust = MathF.Max(volumetric, 0);
        HasVolumetric |= dust > 0;
        return fastMoving ? -(dust + 1) : dust;
    }

    private Span<float> NextSun()
    {
        if ((DirectionalCount + 1) * FloatsPerLight > _suns.Length) Array.Resize(ref _suns, _suns.Length * 2);
        var record = new Span<float>(_suns, DirectionalCount++ * FloatsPerLight, FloatsPerLight);
        record.Clear();
        return record;
    }

    /// <summary>The smallest sphere that holds all a spot lights: its cone, no farther than its range. A narrow one's goes
    /// through its tip and its rim, a wide one's middle lies on the plane of its rim.</summary>
    internal static (Vector3 Middle, float Radius) SphereOfCone(Vector3 tip, Vector3 way, float angle, float range)
    {
        var (sine, cosine) = MathF.SinCos(angle);
        if (cosine < sine) return (tip + way * (range * cosine), range * sine);
        var radius = range / (2 * cosine);
        return (tip + way * radius, radius);
    }

    /// <summary>The next binned light's record, the sphere it lights in and its depth kept for sorting.</summary>
    private Span<float> NextBinned(Vector3 middle, float radius, Vector4 viewRow)
    {
        var count = BinnedCount;
        if (count + 1 > _spheres.Length) MakeRoom(_spheres.Length * 2);
        var along = Vector3.Dot(new Vector3(viewRow.X, viewRow.Y, viewRow.Z), middle) + viewRow.W;
        _spheres[count] = new Vector4(middle, radius);
        _depths[count] = along;
        _order[count] = count;
        Farthest = MathF.Max(Farthest, along + radius);
        BinnedCount++;
        var record = new Span<float>(_binned, count * FloatsPerLight, FloatsPerLight);
        record.Clear();
        return record;
    }

    /// <summary>Room for <paramref name="capacity"/> binned lights.</summary>
    private void MakeRoom(int capacity)
    {
        Array.Resize(ref _binned, capacity * FloatsPerLight);
        Array.Resize(ref _spheres, capacity);
        Array.Resize(ref _sortedSpheres, capacity);
        Array.Resize(ref _depths, capacity);
        Array.Resize(ref _order, capacity);
    }

    /// <summary>One number of all that was uploaded of the lights: another once any of them changed, came or went.</summary>
    internal int Told()
    {
        var told = new HashCode();
        told.AddBytes(MemoryMarshal.AsBytes(_texels.AsSpan(0, (DirectionalCount + BinnedCount) * FloatsPerLight)));
        return told.ToHashCode();
    }

    /// <summary>The suns, then the binned lights nearest first, into the texture; their spheres into the buffer: once
    /// the frame's shadows are written into their records.</summary>
    internal void Upload()
    {
        var total = DirectionalCount + BinnedCount;
        Array.Sort(_depths, _order, 0, BinnedCount);
        if (total * FloatsPerLight > _texels.Length) Array.Resize(ref _texels, Math.Max(_texels.Length * 2, total * FloatsPerLight));
        _suns.AsSpan(0, DirectionalCount * FloatsPerLight).CopyTo(_texels);
        for (var at = 0; at < BinnedCount; at++)
        {
            var from = _order[at];
            _binned.AsSpan(from * FloatsPerLight, FloatsPerLight).CopyTo(_texels.AsSpan((DirectionalCount + at) * FloatsPerLight));
            _sortedSpheres[at] = _spheres[from];
        }
        // The decals' rows come after the lights' kept rows: those grow by doubling, so that the decals' seldom move.
        var lightRows = Math.Max(ThreadGroups.For(total, LightsPerRow), 1);
        var moved = lightRows > _lightRows;
        if (moved) _lightRows = Math.Max(lightRows, _lightRows * 2);
        var rows = _lightRows + _decalRows;
        if (rows > _rows || moved)
        {
            _device.Destroy(Texture);
            Texture = MakeTexture(rows);
            Remade = true;
            TextureRemade = true;
        }
        if (total > 0)
        {
            // Whole rows up to the last light: the texture's rows are a light-row each.
            var floatsPerRow = LightsPerRow * FloatsPerLight;
            var usedRows = ThreadGroups.For(total, LightsPerRow);
            if (usedRows * floatsPerRow > _texels.Length) Array.Resize(ref _texels, usedRows * floatsPerRow);
            _device.WriteTexture(Texture, MemoryMarshal.AsBytes(_texels.AsSpan(0, usedRows * floatsPerRow)),
                new TextureRegion(0, 0, 0, 0, LightsPerRow * TexelsPerLight, (uint)usedRows, 1));
        }
        if (BinnedCount > _sphereCapacity)
        {
            _sphereCapacity = Math.Max(BinnedCount, _sphereCapacity * 2);
            _device.Destroy(Spheres);
            Spheres = _device.CreateBuffer(BufferKind.Storage, (nuint)(_sphereCapacity * Marshal.SizeOf<Vector4>()), false, "3D light spheres");
            Remade = true;
        }
        if (BinnedCount > 0) _device.UpdateBuffer<Vector4>(Spheres, 0, _sortedSpheres.AsSpan(0, BinnedCount));
        _profiles.Upload();
    }

    private Texture MakeTexture(int rows)
    {
        _rows = rows;
        return _device.CreateTexture(new TextureDesc
        {
            Width = LightsPerRow * TexelsPerLight, Height = (uint)rows, Format = Format.Rgba32Float, Usage = Usage.Sampled,
        }, label: "3D lights");
    }

    public void Dispose()
    {
        _profiles.Forget();
        _device.Destroy(Texture);
        _device.Destroy(Spheres);
    }
}

/// <summary>Every IES profile a light has used, each a band of the lighting tables' rows: its columns down from the
/// light's axis, its rows round it. The tables have room for so many bands; a light whose profile is past them is
/// drawn without it, said once.</summary>
internal sealed class ProfileAtlas(LightingTables tables)
{
    private readonly List<IesProfile> _profiles = [];
    /// <summary>The bands whose profile is not in the tables yet.</summary>
    private readonly List<int> _unwritten = [];
    private bool _warned;

    public float BandOf(IesProfile profile)
    {
        var band = profile.Places.In(this);
        if (band < 0)
        {
            if (_profiles.Count >= LightingTables.ProfileBands)
            {
                if (!_warned) Log.Warning($"IES profiles are limited to {LightingTables.ProfileBands}. Lights with further profiles are drawn without them.");
                _warned = true;
                return -1;
            }
            band = _profiles.Count;
            profile.Places.Put(this, band);
            _profiles.Add(profile);
            _unwritten.Add(band);
        }
        return band;
    }

    /// <summary>Has <paramref name="now"/>, read again from the same file, in the band of <paramref name="before"/>.</summary>
    public void Exchange(IesProfile now, IesProfile before)
    {
        var band = before.Places.In(this);
        before.Places.Forget(this);
        now.Places.Put(this, band);
        _profiles[band] = now;
        _unwritten.Add(band);
    }

    /// <summary>The profiles stay, for another atlas to take in, and know this one no more.</summary>
    public void Forget()
    {
        foreach (var profile in _profiles) profile.Places.Forget(this);
    }

    public void Upload()
    {
        foreach (var band in _unwritten) tables.WriteProfile(band, _profiles[band].Shares);
        _unwritten.Clear();
    }
}
