// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;
using Uuid = Fluxion.Id.Uuid;

namespace Fluxion.Renderer3D;

/// <summary>A lightmap being baked by <see cref="SceneRenderer3D.BakeLightmap"/>: each frame the renderer draws takes it
/// further, once the world's distance field is whole. <see cref="Result"/> holds the lightmap when it is done, for a
/// <see cref="LightmapGI3D"/>'s <see cref="LightmapGI3D.Data"/>.</summary>
public sealed class LightmapBake3D
{
    internal LightmapBake3D(LightmapGI3D settings) => Settings = settings;

    public LightmapGI3D Settings { get; }
    /// <summary>How far it has come, from nought to one.</summary>
    public float Progress => Steps == 0 ? 0 : (float)StepsDone / Steps;
    public bool Done => Result is not null;
    public Lightmap3D? Result { get; internal set; }
    /// <summary>The lightmapped instances and how many texels they were given.</summary>
    public int Instances => Places.Length;
    public int Texels => TexelOf.Length;

    internal int Width, Height, Steps, StepsDone, TexelsPerStep, RaysPerStep;
    /// <summary>Each lit texel's place in the lightmap, row by row.</summary>
    internal int[] TexelOf = [];
    /// <summary>Each lit texel's normal, for the smoothing to keep to texels facing alike.</summary>
    internal Vector3[] Normals = [];
    /// <summary>The chart each lit texel is in or round, numbered across the instances: what the smoothing and the
    /// filling keep to.</summary>
    internal int[] Charts = [];
    /// <summary>Whether each lit texel is round its chart rather than in it.</summary>
    internal bool[] Round = [];
    /// <summary>Each instance's mesh and its square in the lightmap, for the seams to be found on.</summary>
    internal (Mesh3D Mesh, int Side, int X, int Y)[] Laid = [];
    internal LightmapPlace3D[] Places = [];
}

/// <summary>Bakes the light from everywhere onto the still meshes with lightmap UVs (<see cref="Mesh3D.Unwrapped"/>):
/// each instance is given a square of the lightmap as large as its lightmap UVs' square is in the world at the
/// <see cref="LightmapGI3D"/>'s texels a metre, the squares packed in rows; every texel a triangle covers the middle of
/// becomes a place and a normal in the world. Then, a step a frame, the texels' rays go out through the world's
/// distance field and are lit where they end as the probes' are (gi-lightmap-trace, gi-lightmap-shade), each texel
/// summing its light as linear spherical harmonics. When all have gone, the sums are read back; texels whose rays met
/// mostly backs are inside something, and they and those no triangle covers take their neighbours' light, out across
/// the gaps between the charts that the lightmap's bicubic read reaches into.</summary>
internal sealed class LightmapBaker3D : IDisposable
{
    /// <summary>How much smaller charts are made each time they do not fit, and the fewest texels a metre is given.</summary>
    private const float Shrink = 0.9f, LeastTexelsPerUnit = 0.01f;
    /// <summary>Rays a texel sends in a step, and the most rays a step: as many as the probes trace a frame, so that a
    /// step's trace, one dispatch, takes 25 ms on a Vega 10 (92 ms at 1 << 20 for a 1024×1024 lightmap's 331,426
    /// texels), far from the two seconds after which Windows takes a GPU to have hung.</summary>
    private const int RaysPerStep = 8, MostRaysAStep = 1 << 18;
    /// <summary>The share of a texel's rays that met backs past which it is taken to be inside something.</summary>
    private const float InsideShare = 0.5f;
    /// <summary>How far the gaps are filled out from the lit texels.</summary>
    private const int FillTexels = 8;
    /// <summary>How far out of its charts a mesh's texels are lit as its triangles' planes carried on: as far as the
    /// bicubic read reaches past a texel's middle, and half a texel more.</summary>
    private const float ReachTexels = 2.5f;
    /// <summary>How much a stitched texel holds to its own light against the seams' pull, and the solver's most steps.</summary>
    private const float StitchHold = 0.05f;
    private const int StitchSteps = 64;
    /// <summary>How alike the normals on a seam's two sides must be for it to be stitched.</summary>
    private const float SmoothSeam = 0.99f;
    /// <summary>The least a smoothing neighbour must face the texel's way to count.</summary>
    private const float SmoothFacing = 0.9f;
    private const int LeastSide = 64, RowGroups = 1024, GroupSize = 64;

    private readonly Device _device;
    private readonly ShaderLibrary3D _shaders;
    private readonly bool _bindless;
    /// <summary>Made for the first bake: a game that bakes nothing does not wait for them.</summary>
    private Pipeline _trace, _shade;
    private readonly GpuBuffer _uniform;
    private readonly Sampler _repeat, _point;
    private GpuBuffer _texels, _rays, _sums;
    private GraphResource _gTexels, _gRays, _gSums;
    private int _tracePass, _shadePass;
    private LightmapBake3D? _bake;
    /// <summary>Whether the frame's step ran, so its sums are in.</summary>
    private bool _stepped;
    private bool _remade;

    /// <summary>The shaders that send a bake's rays and light what they meet.</summary>
    public static string[] Shaders(bool bindless) => ["gi-lightmap-trace", bindless ? "gi-lightmap-shade" : "gi-lightmap-shade-array"];

    public LightmapBaker3D(Device device, ShaderLibrary3D shaders, bool bindless)
    {
        _device = device;
        _shaders = shaders;
        _bindless = bindless;
        _uniform = device.CreateBuffer(BufferKind.Uniform, 16, true, "3D lightmap bake");
        _repeat = device.CreateSampler(new SamplerDesc { MinFilter = Filter.Linear, MagFilter = Filter.Linear, WrapU = Wrap.Repeat, WrapV = Wrap.Repeat, WrapW = Wrap.Repeat });
        _point = device.CreateSampler(new SamplerDesc { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest, WrapU = Wrap.Clamp, WrapV = Wrap.Clamp, WrapW = Wrap.Clamp });
        (_texels, _rays, _sums) = (Placeholder("texels"), Placeholder("rays"), Placeholder("sums"));
    }

    private GpuBuffer Placeholder(string what) => _device.CreateBuffer(BufferKind.Storage, 64, false, $"3D lightmap bake {what}");

    public Action<CommandList>? BindBlock, BindShading;
    public bool Baking => _bake is { Done: false };

    /// <summary>Lays the lightmap out over the world's still lightmapped instances and finds its texels' places, for the
    /// frames after to light.</summary>
    public LightmapBake3D Start(GameWorld world, ResourceManager resources, LightmapGI3D settings)
    {
        if (_trace.IsNone)
        {
            var names = Shaders(_bindless);
            _shaders.Prepare([.. names.Select(name => new ShaderLibrary3D.Variant(name))]);
            (_trace, _shade) = (_shaders.CreateCompute(names[0]), _shaders.CreateCompute(names[1]));
        }
        var bake = new LightmapBake3D(settings);
        var transforms = world.ModuleOrAdd<Transforms3D>();
        var found = new List<(EntityId Entity, Mesh3D Mesh, Matrix4x4 Matrix)>();
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>())
        {
            var locals = chunk.Column<Transform3D>(0);
            var meshes = chunk.Column<MeshInstance3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
            {
                if (meshes[row].GiMode != GiMode3D.Static || !meshes[row].Visible || meshes[row].Mesh.IsNone) continue;
                if (resources.Get(meshes[row].Mesh) is not { LightmapUvs: not null, Skinned: false } mesh) continue;
                if (!transforms.TryResolve(entities[row], locals[row], 1, out var placed)) continue;
                found.Add((entities[row], mesh, placed.Matrix));
            }
        }
        // Each instance's square: its lightmap UVs' side in the world, at the texels a metre asked for, but no fewer
        // than its charts' gaps need.
        var density = MathF.Max(settings.TexelsPerUnit, LeastTexelsPerUnit);
        var sides = new int[found.Count];
        for (var at = 0; at < found.Count; at++)
        {
            var (mesh, matrix) = (found[at].Mesh, found[at].Matrix);
            var scale = MathF.Cbrt(MathF.Abs(matrix.GetDeterminant()));
            sides[at] = Math.Max((int)MathF.Ceiling(mesh.LightmapSide * scale * density), Math.Max(mesh.LightmapTexels, 4));
        }
        var corners = new (int X, int Y)[found.Count];
        var (width, height) = Pack(sides, corners, settings.MaxTexels);
        bake.Width = width;
        bake.Height = height;
        var texelOf = new List<int>();
        var samples = new List<Vector4>();
        var normals = new List<Vector3>();
        var charts = new List<int>();
        var roundTexels = new List<int>();
        var chartCount = 0;
        var taken = new bool[width * height];
        var places = new LightmapPlace3D[found.Count];
        for (var at = 0; at < found.Count; at++)
        {
            var (entity, mesh, matrix) = found[at];
            var uuid = world.Tree.UuidOf(entity);
            if (uuid.IsNil)
            {
                uuid = EntityTree.NewUuid();
                world.Tree.TrySetUuid(entity, uuid);
            }
            var side = sides[at];
            places[at] = new LightmapPlace3D(uuid, new Vector2((float)side / width, (float)side / height),
                new Vector2((float)corners[at].X / width, (float)corners[at].Y / height));
            Matrix4x4.Invert(matrix, out var inverse);
            var normalMatrix = Matrix4x4.Transpose(inverse);
            chartCount += Rasterise(mesh, matrix, normalMatrix, side, corners[at], width, taken, texelOf, samples, normals, charts, roundTexels, chartCount);
        }
        bake.Places = places;
        bake.Laid = [.. found.Select((instance, at) => (instance.Mesh, sides[at], corners[at].X, corners[at].Y))];
        bake.TexelOf = [.. texelOf];
        bake.Normals = [.. normals];
        bake.Charts = [.. charts];
        bake.Round = new bool[texelOf.Count];
        foreach (var round in roundTexels) bake.Round[round] = true;
        bake.TexelsPerStep = Math.Max(1, Math.Min(texelOf.Count, MostRaysAStep / RaysPerStep));
        bake.RaysPerStep = RaysPerStep;
        var passes = ThreadGroups.For(settings.Rays, RaysPerStep);
        var chunks = ThreadGroups.For(texelOf.Count, bake.TexelsPerStep);
        bake.Steps = passes * chunks;
        _device.Destroy(_texels);
        _device.Destroy(_rays);
        _device.Destroy(_sums);
        if (texelOf.Count == 0)
        {
            (_texels, _rays, _sums) = (Placeholder("texels"), Placeholder("rays"), Placeholder("sums"));
            bake.Result = new Lightmap3D(width, height, new Half[width * height * Lightmap3D.PlaneChannels * Lightmap3D.Planes], places, []);
        }
        else
        {
            _texels = _device.CreateBuffer<Vector4>(BufferKind.Storage, CollectionsMarshal.AsSpan(samples), label: "3D lightmap bake texels");
            _rays = _device.CreateBuffer(BufferKind.Storage, (nuint)(bake.TexelsPerStep * RaysPerStep * 16), false, "3D lightmap bake rays");
            _sums = _device.CreateBuffer<Vector4>(BufferKind.Storage, new Vector4[texelOf.Count * 4], label: "3D lightmap bake sums");
        }
        _remade = true;
        _stepped = false;
        _bake = bake;
        return bake;
    }

    /// <summary>Packs squares of <paramref name="sides"/> texels in rows, largest first, into the smallest lightmap
    /// that holds them, no wider than <paramref name="most"/>; smaller squares where even that is too small.</summary>
    private static (int Width, int Height) Pack(int[] sides, (int X, int Y)[] corners, int most)
    {
        if (sides.Length == 0) return (LeastSide, LeastSide);
        var order = Enumerable.Range(0, sides.Length).OrderByDescending(at => sides[at]).ToArray();
        for (var shrink = 1f; ; shrink *= Shrink)
        {
            for (var side = LeastSide; side <= most; side *= 2)
            {
                var (x, y, row) = (0, 0, 0);
                var fits = true;
                foreach (var at in order)
                {
                    var size = Math.Max(4, (int)(sides[at] * shrink));
                    if (size > side) { fits = false; break; }
                    if (x + size > side) (x, y, row) = (0, y + row, 0);
                    if (y + size > side) { fits = false; break; }
                    corners[at] = (x, y);
                    (x, row) = (x + size, Math.Max(row, size));
                }
                if (!fits) continue;
                if (shrink < 1) foreach (var at in order) sides[at] = Math.Max(4, (int)(sides[at] * shrink));
                return (side, side);
            }
        }
    }

    /// <summary>The texels whose middles <paramref name="mesh"/>'s triangles cover in its square, each a place and a
    /// normal in the world; then those round its charts as far as the lightmap's bicubic read reaches, each lit as its
    /// nearest triangle's plane carried on to it, so that the light at a chart's edge leans on as it does inside rather
    /// than flattening into copies of the edge, and the two sides of a seam meet.</summary>
    private static int Rasterise(Mesh3D mesh, Matrix4x4 matrix, Matrix4x4 normalMatrix, int side, (int X, int Y) corner, int width,
        bool[] taken, List<int> texelOf, List<Vector4> samples, List<Vector3> normals, List<int> charts, List<int> rounds, int firstChart)
    {
        var uvs = mesh.LightmapUvs!;
        var indices = mesh.Indices;
        var (chartOf, count) = ChartsOf(mesh);
        var origin = new Vector2(corner.X, corner.Y);
        // The texels round the charts: their nearest triangle, how near, and where they are against its corners.
        var round = new Dictionary<int, (float Distance, int Triangle, Vector3 Weights)>();
        for (var at = 0; at < indices.Length; at += 3)
        {
            var (first, second, third) = (uvs[indices[at]] * side + origin, uvs[indices[at + 1]] * side + origin, uvs[indices[at + 2]] * side + origin);
            var area = (second.X - first.X) * (third.Y - first.Y) - (second.Y - first.Y) * (third.X - first.X);
            if (MathF.Abs(area) < Least.Squared) continue;
            var low = Vector2.Max(Vector2.Min(Vector2.Min(first, second), third) - new Vector2(ReachTexels), origin);
            var high = Vector2.Min(Vector2.Max(Vector2.Max(first, second), third) + new Vector2(ReachTexels), origin + new Vector2(side));
            for (var y = (int)MathF.Floor(low.Y); y < (int)MathF.Ceiling(high.Y); y++)
                for (var x = (int)MathF.Floor(low.X); x < (int)MathF.Ceiling(high.X); x++)
                {
                    var middle = new Vector2(x + 0.5f, y + 0.5f);
                    var firstWeight = ((second.X - middle.X) * (third.Y - middle.Y) - (second.Y - middle.Y) * (third.X - middle.X)) / area;
                    var secondWeight = ((third.X - middle.X) * (first.Y - middle.Y) - (third.Y - middle.Y) * (first.X - middle.X)) / area;
                    var weights = new Vector3(firstWeight, secondWeight, 1 - firstWeight - secondWeight);
                    var texel = y * width + x;
                    if (taken[texel]) continue;
                    const float Edge = -1e-4f;
                    if (weights.X >= Edge && weights.Y >= Edge && weights.Z >= Edge)
                    {
                        taken[texel] = true;
                        round.Remove(texel);
                        AddSample(mesh, matrix, normalMatrix, at, weights, weights, texel, texelOf, samples, normals);
                        charts.Add(firstChart + chartOf[at / 3]);
                        continue;
                    }
                    var distance = MathF.Min(Segment(middle, first, second), MathF.Min(Segment(middle, second, third), Segment(middle, third, first)));
                    if (distance <= ReachTexels && (!round.TryGetValue(texel, out var best) || distance < best.Distance))
                        round[texel] = (distance, at, weights);
                }
        }
        foreach (var (texel, (_, triangle, weights)) in round)
        {
            if (taken[texel]) continue;
            taken[texel] = true;
            // The place carried on along the plane; the normal of the triangle's nearest point.
            var clamped = Vector3.Max(weights, Vector3.Zero);
            AddSample(mesh, matrix, normalMatrix, triangle, weights, clamped / (clamped.X + clamped.Y + clamped.Z), texel, texelOf, samples, normals);
            charts.Add(firstChart + chartOf[triangle / 3]);
            rounds.Add(texelOf.Count - 1);
        }
        return count;
    }

    /// <summary>Each triangle's chart: the triangles joined through the vertices they share, which the unwrap splits
    /// where charts meet.</summary>
    private static (int[] ChartOf, int Count) ChartsOf(Mesh3D mesh)
    {
        var indices = mesh.Indices;
        var parent = new int[mesh.VertexCount];
        for (var vertex = 0; vertex < parent.Length; vertex++) parent[vertex] = vertex;
        int Root(int vertex)
        {
            while (parent[vertex] != vertex) vertex = parent[vertex] = parent[parent[vertex]];
            return vertex;
        }
        for (var at = 0; at < indices.Length; at += 3)
        {
            parent[Root((int)indices[at + 1])] = Root((int)indices[at]);
            parent[Root((int)indices[at + 2])] = Root((int)indices[at]);
        }
        var numbers = new Dictionary<int, int>();
        var chartOf = new int[indices.Length / 3];
        for (var triangle = 0; triangle < chartOf.Length; triangle++)
        {
            var root = Root((int)indices[triangle * 3]);
            if (!numbers.TryGetValue(root, out var number)) numbers[root] = number = numbers.Count;
            chartOf[triangle] = number;
        }
        return (chartOf, numbers.Count);
    }

    private static void AddSample(Mesh3D mesh, Matrix4x4 matrix, Matrix4x4 normalMatrix, int at, Vector3 placeWeights, Vector3 normalWeights, int texel,
        List<int> texelOf, List<Vector4> samples, List<Vector3> normals)
    {
        var (ia, ib, ic) = ((int)mesh.Indices[at], (int)mesh.Indices[at + 1], (int)mesh.Indices[at + 2]);
        var place = Vector3.Transform(mesh.Positions[ia] * placeWeights.X + mesh.Positions[ib] * placeWeights.Y + mesh.Positions[ic] * placeWeights.Z, matrix);
        var normal = Vector3.TransformNormal(mesh.Normals[ia] * normalWeights.X + mesh.Normals[ib] * normalWeights.Y + mesh.Normals[ic] * normalWeights.Z, normalMatrix);
        normal = normal.LengthSquared() > Least.Squared ? Vector3.Normalize(normal) : Vector3.UnitY;
        texelOf.Add(texel);
        samples.Add(new Vector4(place, 0));
        samples.Add(new Vector4(normal, 0));
        normals.Add(normal);
    }

    /// <summary>How far <paramref name="point"/> is from the segment from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static float Segment(Vector2 point, Vector2 from, Vector2 to)
    {
        var along = to - from;
        var share = Math.Clamp(Vector2.Dot(point - from, along) / MathF.Max(along.LengthSquared(), Least.Squared), 0, 1);
        return Vector2.Distance(point, from + along * share);
    }

    public void Build(RenderGraph graph, DistanceFields3D fields, GraphResource atlas, GraphResource skyAtlas, GraphResource probesRead)
    {
        _gTexels = graph.Import(_texels, "lightmap bake texels");
        _gRays = graph.Import(_rays, "lightmap bake rays");
        _gSums = graph.Import(_sums, "lightmap bake sums");
        var trace = graph.AddPass("trace the lightmap", list => Trace(list, fields)).Binds(_gTexels).Writes(_gRays);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) trace.Reads(fields.DistancesResource(cascade)).Reads(fields.OwnersResource(cascade));
        _tracePass = trace.Index;
        var shade = graph.AddPass("shade the lightmap", list => Shade(list, fields)).Binds(_gTexels).Binds(_gRays).Writes(_gSums)
            .Binds(fields.InstancesResource).Binds(fields.MeshFieldsResource).Binds(fields.MaterialsResource).Reads(fields.MeshSurfacesResource).Reads(atlas).Reads(skyAtlas).Writes(probesRead);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) shade.Reads(fields.DistancesResource(cascade));
        _shadePass = shade.Index;
    }

    /// <summary>Whether the buffers were made again, for the graph to take; then readies the frame's step, where
    /// <paramref name="ready"/> says the field and probes are, and finishes the bake when the last step's sums are in.</summary>
    public bool Update(bool ready)
    {
        var remade = _remade;
        _remade = false;
        if (_bake is not { Done: false } bake) return remade;
        if (_stepped)
        {
            _stepped = false;
            bake.StepsDone++;
            if (bake.StepsDone == bake.Steps)
            {
                Finish(bake);
                return remade;
            }
        }
        if (!ready) return remade;
        var chunks = ThreadGroups.For(bake.Texels, bake.TexelsPerStep);
        var (round, chunk) = (bake.StepsDone / chunks, bake.StepsDone % chunks);
        var first = chunk * bake.TexelsPerStep;
        var count = Math.Min(bake.TexelsPerStep, bake.Texels - first);
        Span<uint> step = [(uint)first, (uint)count, (uint)RaysPerStep, (uint)(round * RaysPerStep)];
        _device.UpdateBuffer<uint>(_uniform, 0, step);
        _stepped = true;
        return remade;
    }

    public void Reimport(RenderGraph graph)
    {
        graph.Replace(_gTexels, _texels);
        graph.Replace(_gRays, _rays);
        graph.Replace(_gSums, _sums);
    }

    public void Enable(RenderGraph graph)
    {
        graph.SetEnabled(_tracePass, _stepped);
        graph.SetEnabled(_shadePass, _stepped);
    }

    private (uint X, uint Y) Groups(int items)
    {
        var groups = ThreadGroups.For(items, GroupSize);
        return ((uint)Math.Min(groups, RowGroups), (uint)(ThreadGroups.For(groups, RowGroups)));
    }

    private void Trace(CommandList list, DistanceFields3D fields)
    {
        var bake = _bake!;
        list.SetPipeline(_trace);
        BindBlock?.Invoke(list);
        list.SetUniformBuffer(1, _uniform, 0, 16);
        list.SetStorageBuffer(0, _texels);
        list.SetStorageBuffer(1, _rays);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++)
        {
            list.SetTexture((uint)cascade, fields.Distances[cascade], _repeat);
            list.SetTexture((uint)(DistanceFields3D.Cascades + cascade), fields.Owners[cascade], _point);
        }
        var (x, y) = Groups(bake.TexelsPerStep * RaysPerStep);
        list.Dispatch(x, y);
    }

    private void Shade(CommandList list, DistanceFields3D fields)
    {
        var bake = _bake!;
        list.SetPipeline(_shade);
        BindShading?.Invoke(list);
        BindBlock?.Invoke(list);
        list.SetUniformBuffer(1, _uniform, 0, 16);
        list.SetStorageBuffer(0, _texels);
        list.SetStorageBuffer(1, _rays);
        list.SetStorageBuffer(2, fields.Instances.Buffer);
        list.SetStorageBuffer(3, fields.MeshFields.Buffer);
        list.SetStorageBuffer(6, fields.Materials.Buffer);
        list.SetStorageBuffer(4, _sums);
        list.SetTexture(7, fields.MeshSurfaces, _point);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++) list.SetTexture((uint)(10 + cascade), fields.Distances[cascade], _repeat);
        var (x, y) = Groups(bake.TexelsPerStep);
        list.Dispatch(x, y);
    }

    /// <summary>The sums read back and made the lightmap: each lit texel's harmonics, smoothed among its neighbours that
    /// face alike where the bake asks it, and carried out over the texels no triangle covers and those inside
    /// something.</summary>
    private void Finish(LightmapBake3D bake)
    {
        var sums = new Vector4[bake.Texels * 4];
        _device.ReadBuffer<Vector4>(_sums, 0, sums);
        var (width, height) = (bake.Width, bake.Height);
        const int Numbers = Lightmap3D.PlaneChannels * Lightmap3D.Planes;
        var light = new float[width * height * Numbers];
        var lit = new bool[width * height];
        // Each texel's chart, or none for those past the charts' reach.
        var chart = new int[width * height];
        Array.Fill(chart, -1);
        var round = new bool[width * height];
        var facing = new Vector3[width * height];
        for (var at = 0; at < bake.Texels; at++)
        {
            var (s0, s1, s2, s3) = (sums[at * 4], sums[at * 4 + 1], sums[at * 4 + 2], sums[at * 4 + 3]);
            var rays = s3.X;
            var texel = bake.TexelOf[at];
            chart[texel] = bake.Charts[at];
            round[texel] = bake.Round[at];
            if (rays <= 0 || s3.Y > rays * InsideShare) continue;
            lit[texel] = true;
            facing[texel] = bake.Normals[at];
            Span<float> numbers = light.AsSpan(texel * Numbers, Numbers);
            // Half the mean light from all round; the mean of the light times its way for the lean.
            var (half, mean) = (0.5f / rays, 1f / rays);
            (s0 * new Vector4(half, half, half, mean)).CopyTo(numbers);
            (s1 * mean).CopyTo(numbers[4..]);
            (s2 * mean).CopyTo(numbers[8..]);
        }
        InSight(lit, chart, round, width, height);
        if (bake.Settings.Denoise) Smooth(light, lit, facing, chart, width, height);
        // A chart's texels inside something take its own light, never another's across a gap; then the texels past
        // the charts' reach take what is nearest.
        Fill(light, lit, chart, width, height, ownChart: true);
        Fill(light, lit, chart, width, height, ownChart: false);
        Stitch(light, bake.Laid, width, height);
        // Plane by plane, each row by row.
        var coefficients = new Half[width * height * Numbers];
        for (var texel = 0; texel < width * height; texel++)
            for (var number = 0; number < Numbers; number++)
                coefficients[(number / Lightmap3D.PlaneChannels * width * height + texel) * Lightmap3D.PlaneChannels + number % Lightmap3D.PlaneChannels] =
                    (Half)light[texel * Numbers + number];
        bake.Result = new Lightmap3D(width, height, coefficients, bake.Places, []);
        _device.Destroy(_texels);
        _device.Destroy(_rays);
        _device.Destroy(_sums);
        (_texels, _rays, _sums) = (Placeholder("texels"), Placeholder("rays"), Placeholder("sums"));
        _remade = true;
    }

    /// <summary>Where a mesh's charts meet on a smooth surface (the same normals on both sides: a hard edge's two sides
    /// are lit apart), the two sides' light made to agree as the lightmap's bicubic read takes it at points along each
    /// seam, each texel moving as little as it may: least squares, solved by conjugate gradients over the texels the
    /// reads touch, the twelve numbers of a texel apart.</summary>
    private static void Stitch(float[] light, (Mesh3D Mesh, int Side, int X, int Y)[] laid, int width, int height)
    {
        const int Numbers = Lightmap3D.PlaneChannels * Lightmap3D.Planes;
        var variableOf = new Dictionary<int, int>();
        var rows = new List<(int[] Variables, float[] Weights)>();
        Span<int> texels = stackalloc int[32];
        Span<float> weights = stackalloc float[32];
        foreach (var (mesh, side, x, y) in laid)
        {
            var uvs = mesh.LightmapUvs!;
            var indices = mesh.Indices;
            // Each edge by its two places, as each triangle beside it has its lightmap UVs.
            var edges = new Dictionary<(Vector3, Vector3), (Vector2 From, Vector2 To, Vector3 FromNormal, Vector3 ToNormal)>();
            for (var at = 0; at < indices.Length; at += 3)
                for (var corner = 0; corner < 3; corner++)
                {
                    var (from, to) = ((int)indices[at + corner], (int)indices[at + (corner + 1) % 3]);
                    var (placeFrom, placeTo) = (mesh.Positions[from], mesh.Positions[to]);
                    if (edges.Remove((placeTo, placeFrom), out var other))
                    {
                        // The same edge the other way round: a seam where the lightmap UVs differ.
                        var (uvFrom, uvTo) = (uvs[from], uvs[to]);
                        if (Vector2.DistanceSquared(uvFrom, other.To) < Least.Squared && Vector2.DistanceSquared(uvTo, other.From) < Least.Squared) continue;
                        if (Vector3.Dot(mesh.Normals[from], other.ToNormal) < SmoothSeam || Vector3.Dot(mesh.Normals[to], other.FromNormal) < SmoothSeam) continue;
                        var origin = new Vector2(x, y);
                        var (a0, a1) = (uvFrom * side + origin, uvTo * side + origin);
                        var (b0, b1) = (other.To * side + origin, other.From * side + origin);
                        var points = Math.Max(2, (int)MathF.Ceiling(MathF.Max(Vector2.Distance(a0, a1), Vector2.Distance(b0, b1)) * 2) + 1);
                        for (var point = 0; point < points; point++)
                        {
                            var share = (point + 0.5f) / points;
                            var count = Spline(Vector2.Lerp(a0, a1, share), 1, width, height, texels, weights, 0);
                            count = Spline(Vector2.Lerp(b0, b1, share), -1, width, height, texels, weights, count);
                            var variables = new int[count];
                            for (var term = 0; term < count; term++)
                            {
                                if (!variableOf.TryGetValue(texels[term], out var variable)) variableOf[texels[term]] = variable = variableOf.Count;
                                variables[term] = variable;
                            }
                            rows.Add((variables, weights[..count].ToArray()));
                        }
                    }
                    else edges[(placeFrom, placeTo)] = (uvs[from], uvs[to], mesh.Normals[from], mesh.Normals[to]);
                }
        }
        if (rows.Count == 0) return;
        var texelOf = new int[variableOf.Count];
        foreach (var (texel, variable) in variableOf) texelOf[variable] = texel;
        var size = texelOf.Length;
        var start = new float[size];
        var solved = new float[size];
        var (residual, direction, product) = (new float[size], new float[size], new float[size]);
        void Apply(float[] values, float[] into)
        {
            for (var variable = 0; variable < size; variable++) into[variable] = StitchHold * values[variable];
            foreach (var (variables, rowWeights) in rows)
            {
                var sum = 0f;
                for (var term = 0; term < variables.Length; term++) sum += rowWeights[term] * values[variables[term]];
                for (var term = 0; term < variables.Length; term++) into[variables[term]] += rowWeights[term] * sum;
            }
        }
        for (var number = 0; number < Numbers; number++)
        {
            for (var variable = 0; variable < size; variable++) solved[variable] = start[variable] = light[texelOf[variable] * Numbers + number];
            // (hold + CᵀC) x = hold * start, from x = start.
            Apply(solved, product);
            var energy = 0f;
            for (var variable = 0; variable < size; variable++)
            {
                residual[variable] = StitchHold * start[variable] - product[variable];
                direction[variable] = residual[variable];
                energy += residual[variable] * residual[variable];
            }
            for (var step = 0; step < StitchSteps && energy > Least.Squared; step++)
            {
                Apply(direction, product);
                var along = 0f;
                for (var variable = 0; variable < size; variable++) along += direction[variable] * product[variable];
                if (along <= 0) break;
                var length = energy / along;
                var next = 0f;
                for (var variable = 0; variable < size; variable++)
                {
                    solved[variable] += length * direction[variable];
                    residual[variable] -= length * product[variable];
                    next += residual[variable] * residual[variable];
                }
                for (var variable = 0; variable < size; variable++) direction[variable] = residual[variable] + next / energy * direction[variable];
                energy = next;
            }
            for (var variable = 0; variable < size; variable++) light[texelOf[variable] * Numbers + number] = solved[variable];
        }
    }

    /// <summary>The sixteen texels the bicubic read at <paramref name="place"/> (in texels) takes and their weights
    /// times <paramref name="sign"/>, put after the first <paramref name="count"/>; how many there are then.</summary>
    private static int Spline(Vector2 place, float sign, int width, int height, Span<int> texels, Span<float> weights, int count)
    {
        var at = place - new Vector2(0.5f);
        var (baseX, baseY) = ((int)MathF.Floor(at.X), (int)MathF.Floor(at.Y));
        var (fx, fy) = (at.X - baseX, at.Y - baseY);
        Span<float> across = stackalloc float[4];
        Span<float> down = stackalloc float[4];
        SplineWeights(fx, across);
        SplineWeights(fy, down);
        for (var row = 0; row < 4; row++)
            for (var column = 0; column < 4; column++)
            {
                var (tx, ty) = (Math.Clamp(baseX - 1 + column, 0, width - 1), Math.Clamp(baseY - 1 + row, 0, height - 1));
                texels[count] = ty * width + tx;
                weights[count++] = sign * across[column] * down[row];
            }
        return count;
    }

    private static void SplineWeights(float share, Span<float> weights)
    {
        var (square, cube) = (share * share, share * share * share);
        weights[0] = (1 - 3 * share + 3 * square - cube) / 6;
        weights[1] = (4 - 6 * square + 3 * cube) / 6;
        weights[2] = (1 + 3 * share + 3 * square - 3 * cube) / 6;
        weights[3] = cube / 6;
    }

    /// <summary>Keeps the light of the texels round a chart only where they join its inside through lit texels of it,
    /// side by side: a plane carried on through a wall is inside it a while, and the light found past it is outside's.</summary>
    private static void InSight(bool[] lit, int[] chart, bool[] round, int width, int height)
    {
        var reached = new bool[lit.Length];
        var waiting = new Queue<int>();
        for (var texel = 0; texel < lit.Length; texel++)
            if (lit[texel] && !round[texel])
            {
                reached[texel] = true;
                waiting.Enqueue(texel);
            }
        while (waiting.TryDequeue(out var texel))
        {
            var (x, y) = (texel % width, texel / width);
            foreach (var (dx, dy) in (ReadOnlySpan<(int, int)>)[(1, 0), (-1, 0), (0, 1), (0, -1)])
            {
                var (nx, ny) = (x + dx, y + dy);
                if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                var other = ny * width + nx;
                if (reached[other] || !lit[other] || chart[other] != chart[texel]) continue;
                reached[other] = true;
                waiting.Enqueue(other);
            }
        }
        for (var texel = 0; texel < lit.Length; texel++) lit[texel] &= reached[texel];
    }

    /// <summary>Each lit texel made the mean of itself and its lit neighbours that face its way, against the grain
    /// few rays leave.</summary>
    private static void Smooth(float[] light, bool[] lit, Vector3[] facing, int[] chart, int width, int height)
    {
        const int Numbers = Lightmap3D.PlaneChannels * Lightmap3D.Planes;
        var smoothed = (float[])light.Clone();
        Span<float> sum = stackalloc float[Numbers];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var texel = y * width + x;
                if (!lit[texel]) continue;
                sum.Clear();
                var weight = 0f;
                for (var dy = -1; dy <= 1; dy++)
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var (nx, ny) = (x + dx, y + dy);
                        if (nx < 0 || ny < 0 || nx >= width || ny >= height) continue;
                        var other = ny * width + nx;
                        if (!lit[other] || chart[other] != chart[texel] || Vector3.Dot(facing[other], facing[texel]) < SmoothFacing) continue;
                        var share = dx == 0 && dy == 0 ? 4f : dx == 0 || dy == 0 ? 2f : 1f;
                        for (var number = 0; number < Numbers; number++) sum[number] += light[other * Numbers + number] * share;
                        weight += share;
                    }
                for (var number = 0; number < Numbers; number++) smoothed[texel * Numbers + number] = sum[number] / weight;
            }
        smoothed.CopyTo(light, 0);
    }

    /// <summary>The texels with no light of their own take the mean of their neighbours that have, a ring at a time:
    /// those in or round a chart from their own chart's, with <paramref name="ownChart"/>, or the others from any.</summary>
    private static void Fill(float[] light, bool[] lit, int[] chart, int width, int height, bool ownChart)
    {
        const int Numbers = Lightmap3D.PlaneChannels * Lightmap3D.Planes;
        var next = (bool[])lit.Clone();
        Span<float> sum = stackalloc float[Numbers];
        for (var ring = 0; ring < FillTexels; ring++)
        {
            var any = false;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var texel = y * width + x;
                    if (lit[texel] || (chart[texel] >= 0) != ownChart) continue;
                    sum.Clear();
                    var count = 0;
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dx = -1; dx <= 1; dx++)
                        {
                            var (nx, ny) = (x + dx, y + dy);
                            if (nx < 0 || ny < 0 || nx >= width || ny >= height || !lit[ny * width + nx]) continue;
                            var other = ny * width + nx;
                            if (ownChart && chart[other] != chart[texel]) continue;
                            for (var number = 0; number < Numbers; number++) sum[number] += light[other * Numbers + number];
                            count++;
                        }
                    if (count == 0) continue;
                    for (var number = 0; number < Numbers; number++) light[texel * Numbers + number] = sum[number] / count;
                    next[texel] = any = true;
                }
            if (!any) break;
            next.CopyTo(lit, 0);
        }
    }

    public void Dispose()
    {
        _device.Destroy(_trace);
        _device.Destroy(_shade);
        _device.Destroy(_uniform);
        _device.Destroy(_repeat);
        _device.Destroy(_point);
        _device.Destroy(_texels);
        _device.Destroy(_rays);
        _device.Destroy(_sums);
    }
}
