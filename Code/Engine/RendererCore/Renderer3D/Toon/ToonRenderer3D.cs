// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What the toon surfaces need besides their shading: the world's toon settings and its characters, each with
/// a slot whose number its instances carry, in the toon block (toon-block.fxs); each character's own sharp shadow, a
/// tile of the toon atlas drawn from its main light; and the draws of the toon surfaces whole, for their outlines and
/// those shadows, each a slot of its own of a uniform buffer (toon-draw.fxs).</summary>
internal sealed class ToonRenderer3D : IDisposable
{
    /// <summary>The shortest a character may be, in metres.</summary>
    private const float LeastHeight = 0.01f;
    /// <summary>The uniform slot of the toon block, that of a toon draw's numbers, and the texture slot of the atlas in
    /// the opaque lit passes.</summary>
    public const uint UniformSlot = 6, DrawSlot = 4, AtlasSlot = 14;
    /// <summary>The most characters a frame shades as characters, as the instances' flags can say them: the nearest.</summary>
    public const int MostCharacters = 16;
    private const int CharacterTexels = 16, HeaderBytes = 4 * 16;
    private const int SideTexel = 0, RadiiTexel = 3, KeyTexel = 7, KeyLightTexel = 8, RimTexel = 9, RimLightTexel = 10, FillTexel = 11;
    private const int ShadowXTexel = 12, ShadowYTexel = 13, ShadowZTexel = 14, TileTexel = 15;
    /// <summary>The own shadows' tiles' side in texels, and how many the atlas holds across and down: the nearest characters'.</summary>
    private const int TileSide = 1024, TilesAcross = 2, MostTiles = TilesAcross * TilesAcross;
    /// <summary>What the light an own shadow is drawn from is, as toon.fxs reads it.</summary>
    private const float FromSun = 1, FromKey = 2;
    /// <summary>The radius of the sphere round a character an own shadow covers, a share of its height, and how far up
    /// its middle is, a share of it too.</summary>
    private const float SphereShare = 0.6f, MiddleShare = 0.5f;
    /// <summary>How much a rig must override the scene's light for its key to draw the own shadow in the sun's place.</summary>
    private const float KeyTakesShadow = 0.5f;
    /// <summary>The picture height the line art's widths are said for.</summary>
    private const float LineHeight = 1080;
    /// <summary>A sun's height (the sine of its elevation) over which it is day, and under which night.</summary>
    private const float DayFrom = 0.1f, NightFrom = -0.05f;
    private const int SlotBytes = 256, FirstDraws = 64, PlaneCount = 6;
    private const uint MirroredFlag = 1;

    private static readonly VertexAttribute[] DrawAttributes =
    [
        new(0, VertexFormat.Float3, 0), new(1, VertexFormat.UInt, 12), new(2, VertexFormat.Float2, 16), new(3, VertexFormat.UInt, 28),
        new(4, VertexFormat.Float3, 0, 1), new(5, VertexFormat.UInt, 28, 1),
    ];
    private static readonly uint VertexStride = (uint)Unsafe.SizeOf<GpuVertex>();

    /// <summary>A draw of a toon surface of an instance: its rows now and before, its material, its corners, where its
    /// vertices start now and before, its flags and character, and which passes draw it.</summary>
    private struct Draw
    {
        public Vector4 WorldX, WorldY, WorldZ, PreviousX, PreviousY, PreviousZ;
        public uint Material, FirstIndex, IndexCount, VertexBase, PreviousVertexBase, Flags, Character;
        public bool Outlined, Shadowed;
    }

    /// <summary>A draw's numbers as toon-draw.fxs's uniform block lays them out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct DrawBlock
    {
        public Vector4 WorldX, WorldY, WorldZ, PreviousX, PreviousY, PreviousZ, ShadowX, ShadowY, ShadowZ, Tile, Lens;
        public uint Material, Flags, Character, Unused;
    }

    private readonly Device _device;
    private readonly ShaderLibrary3D _shaders;
    private EntityId[] _characters = new EntityId[MostCharacters];
    private bool _sharing;
    private readonly bool[] _seen = new bool[MostCharacters];
    /// <summary>Each character's tile, or minus one; each tile's character's slot.</summary>
    private readonly int[] _tileOf = new int[MostCharacters], _tileCharacter = new int[MostTiles];
    private readonly Vector4[] _texels = new Vector4[MostCharacters * CharacterTexels];
    private readonly Vector4[] _frustum = new Vector4[PlaneCount];
    /// <summary>The camera's way forward, and the distance at which its view is two metres tall, for screen outlines.</summary>
    private Vector4 _lens;
    private readonly byte[] _block = new byte[HeaderBytes + MostCharacters * CharacterTexels * 16];
    private readonly GpuBuffer _blockBuffer;
    private readonly Texture _placeholder;
    private Texture _atlas;
    private Draw[] _draws = new Draw[FirstDraws];
    private byte[] _blocks = new byte[FirstDraws * SlotBytes];
    private GpuBuffer _drawBuffer;
    private int _count, _capacity, _tiles;
    private LitPipelines3D? _lit;
    private Pipeline _lineArt;
    private GameWorld? _world;
    private GpuBuffer _vertices;
    private uint _layers;
    private CameraView3D _camera;
    private readonly record struct AskedShadow(int Slot, Vector3 Middle, float Radius, Vector3 Toward, float From);

    private readonly NearestFew<EntityId> _charactersNear = new(static places => $"Toon character shading is limited to {places} characters. Only the nearest use it.");
    private readonly NearestFew<AskedShadow> _shadowsNear = new(static places => $"Toon character shadows are limited to {places} characters. Only the nearest have them.");
    /// <summary>The characters nearer ones have the slots of, while there are more than slots.</summary>
    private readonly HashSet<EntityId> _without = [];

    /// <summary>Whether a character has a slot, and its own shadow a tile: for the tests.</summary>
    internal (bool Slot, bool Shadow) PlacesOf(EntityId character) =>
        Array.IndexOf(_characters, character) is >= 0 and var slot ? (true, _tileOf[slot] >= 0) : default;

    public ToonRenderer3D(Device device, ShaderLibrary3D shaders)
    {
        (_device, _shaders) = (device, shaders);
        _blockBuffer = device.CreateBuffer(BufferKind.Uniform, (uint)_block.Length, true, "3D toon");
        _placeholder = device.CreateTexture(new TextureDesc { Width = 1, Height = 1, Format = Format.Depth32Float, Usage = Usage.RenderTarget | Usage.Sampled },
            default, "3D toon atlas placeholder");
        _atlas = _placeholder;
        Array.Fill(_tileOf, -1);
    }

    /// <summary>The atlas the own shadows are drawn into: a texel's placeholder until a character casts one.</summary>
    public Texture Atlas => _atlas;
    /// <summary>Whether the passes of the toon draws have been made: a material is a toon one.</summary>
    public bool Made => _lit is { Outline.IsNone: false };
    /// <summary>This frame's draws with outlines, its instances with toon surfaces in view, and whether a character
    /// casts its own shadow.</summary>
    public int OutlineCount { get; private set; }
    public int InViewCount { get; private set; }
    public bool Shadows => _tiles > 0;
    /// <summary>Whether line art is drawn this frame.</summary>
    public bool LineArt { get; private set; }
    /// <summary>How far round a pixel, in pixels, the line art reads the depth for its widest line (line-art.fxs).</summary>
    public float LineReach { get; private set; }
    /// <summary>Whether the atlas was made this frame, in the placeholder's place.</summary>
    public bool AtlasMade { get; private set; }

    /// <summary>The passes of the toon draws begun with the lit passes, with their material extensions; their pictures from the table or from an array.</summary>
    public void BeginPipelines(LitPipelines3D lit, uint features, bool bindless, Format prepassFormat, Format lightFormat, Format depthFormat)
    {
        if (lit.Kept is not { OutlinePrepass.IsNone: false })
        {
            lit.Begin(OutlinePrepassSetup(OutlinePrepassOf(bindless), lit.Optimization, prepassFormat, depthFormat), made => lit.OutlinePrepass = made);
            lit.Begin(OwnShadowSetup(OwnShadowOf(bindless), lit.Optimization), made => lit.OwnShadow = made);
        }
        if (lit.KeptOpaque is null)
            lit.Begin(Raster(new(OutlineShader + Suffix(bindless), features), lit.Optimization, lightFormat, depthFormat, new DepthState(true, false, Compare.Equal)), made => lit.Outline = made);
    }

    /// <summary>What draws the outlines' hulls into the depth and the characters' own shadows, with the custom surface shaders that say where the holes of some
    /// surfaces are.</summary>
    public static ShaderLibrary3D.Variant OutlinePrepassOf(bool bindless, string? surfaces = null) => new(OutlinePrepassShader + Suffix(bindless), Surfaces: surfaces);
    public static ShaderLibrary3D.Variant OwnShadowOf(bool bindless, string? surfaces = null) => new(OwnShadowShader + Suffix(bindless), Surfaces: surfaces, DepthOnly: true);

    public PipelineSetup OutlinePrepassSetup(ShaderLibrary3D.Variant variant, HlslOptimization optimization, Format prepassFormat, Format depthFormat) =>
        Raster(variant, optimization, prepassFormat, depthFormat, new DepthState(true, true, Compare.Greater));

    public PipelineSetup OwnShadowSetup(ShaderLibrary3D.Variant variant, HlslOptimization optimization) =>
        Raster(variant, optimization, Format.None, Format.Depth32Float, new DepthState(true, true, Compare.Less));

    /// <summary>Draws with <paramref name="lit"/>'s passes from now on.</summary>
    public void UsePipelines(LitPipelines3D lit)
    {
        _lit = lit;
        if (Made && _lineArt.IsNone) _lineArt = _shaders.CreateCompute(LineArtShader);
    }

    private const string OutlinePrepassShader = "outline-prepass", OutlineShader = "outline", OwnShadowShader = "toon-shadow";
    internal const string LineArtShader = "line-art";

    /// <summary>The shaders <see cref="BeginPipelines"/> asks for, for the lit passes to compile ahead beside theirs.</summary>
    public static ShaderLibrary3D.Variant[] Shaders(uint features, bool bindless)
    {
        return [OutlinePrepassOf(bindless), new(OutlineShader + Suffix(bindless), features), OwnShadowOf(bindless), new(LineArtShader)];
    }

    /// <summary>The toon passes read their pictures from the table, or from an array where there is none.</summary>
    private static string Suffix(bool bindless) => bindless ? "" : "-array";

    private PipelineSetup Raster(ShaderLibrary3D.Variant variant, HlslOptimization optimization, Format colour, Format depth, DepthState test)
    {
        var (shader, _) = _shaders.Create(variant.Name, variant.Features, variant.Surfaces, variant.DepthOnly, optimization);
        return new PipelineSetup
        {
            Shader = shader,
            Attributes = DrawAttributes,
            Buffers = [new VertexBufferLayout(VertexStride), new VertexBufferLayout(VertexStride)],
            Depth = test,
            Cull = Cull.None,
            ColorFormats = colour == Format.None ? [] : [colour],
            DepthFormat = depth,
            Label = variant.Name,
        };
    }

    /// <summary>The character the instance of <paramref name="entity"/> belongs to, plus one: the nearest entity up its
    /// tree with a <see cref="ToonCharacter3D"/>, given a slot the first time; nought for none.</summary>
    public uint CharacterOf(GameWorld world, EntityId entity)
    {
        if (!ReferenceEquals(world, _world)) Forget(world);
        for (var at = entity; !at.IsNone; at = world.Tree.ParentOf(at))
            if (!Unsafe.IsNullRef(ref world.Entities.Find<ToonCharacter3D>(at))) return (uint)(SlotOf(at) + 1);
        return 0;
    }

    private void Forget(GameWorld world)
    {
        _world = world;
        if (!_sharing) Array.Fill(_characters, EntityId.None);
        _without.Clear();
    }

    /// <summary>Shades the characters in the slots <paramref name="owner"/> gives them, which the scene's instances
    /// carry: for a renderer drawing the owner's scene through another camera.</summary>
    public void ShareCharacters(ToonRenderer3D owner) => (_characters, _sharing) = (owner._characters, true);

    /// <summary>The slot of a character, given the first free one the first time; minus one when all are taken or nearer ones'.</summary>
    private int SlotOf(EntityId character)
    {
        var free = -1;
        for (var slot = 0; slot < MostCharacters; slot++)
        {
            if (_characters[slot] == character) return slot;
            if (free < 0 && _characters[slot].IsNone) free = slot;
        }
        if (free < 0 || _without.Contains(character)) return -1;
        _characters[free] = character;
        return free;
    }

    /// <summary>Where the world has more characters than slots, frees those of the ones that are not among the nearest: what was theirs is
    /// a nearer one's from the next frame on, when both's instances say so.</summary>
    private void KeepNearest(GameWorld world, Transforms3D transforms, float alpha, Vector3 eye)
    {
        _without.Clear();
        var count = 0;
        foreach (var chunk in world.Entities.Query<Core.Spatial.Transform3D, ToonCharacter3D>()) count += chunk.Length;
        if (count <= MostCharacters) return;
        _charactersNear.Clear();
        foreach (var chunk in world.Entities.Query<Core.Spatial.Transform3D, ToonCharacter3D>())
        {
            var places = chunk.Column<Core.Spatial.Transform3D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
            {
                if (!transforms.TryResolve(entities[row], places[row], alpha, out var root)) continue;
                _without.Add(entities[row]);
                _charactersNear.Add(entities[row], Vector3.Distance(root.Position, eye), hasPlace: Array.IndexOf(_characters, entities[row]) >= 0);
            }
        }
        foreach (var character in _charactersNear.Take(MostCharacters)) _without.Remove(character);
        foreach (ref var character in _characters.AsSpan())
            if (_without.Contains(character)) character = EntityId.None;
    }

    /// <summary>The frame's toon block: the world's settings, its main sun and how far into the night it is, and each
    /// character's head, light rig and own shadow, its slot freed once it is gone.</summary>
    public void Gather(GameWorld world, Transforms3D transforms, float alpha, in CameraView3D camera, uint height)
    {
        if (!ReferenceEquals(world, _world)) Forget(world);
        AtlasMade = false;
        _lens = new Vector4(camera.Forward, camera.Orthographic ? 0 : camera.Projection.M22);
        var settings = new ToonLighting3D();
        foreach (var chunk in world.Entities.Query<ToonLighting3D>())
        {
            if (chunk.Length == 0) continue;
            settings = chunk.Column<ToonLighting3D>(0)[0];
            break;
        }
        var (mainSun, toward, night) = MainSun(world, transforms, alpha);
        Array.Clear(_seen);
        Array.Clear(_texels);
        _tiles = 0;
        _shadowsNear.Clear();
        // Those that draw the scene of another have its slots.
        if (!_sharing) KeepNearest(world, transforms, alpha, camera.Eye);
        Matrix4x4.Invert(camera.View, out var fromView);
        foreach (var chunk in world.Entities.Query<Core.Spatial.Transform3D, ToonCharacter3D>())
        {
            var places = chunk.Column<Core.Spatial.Transform3D>(0);
            var characters = chunk.Column<ToonCharacter3D>(1);
            var rigs = chunk.Optional<CharacterLightRig3D>();
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
            {
                // Its instances were given it as they were gathered: a slot freed just now is given only as the next frame gathers them.
                var slot = Array.IndexOf(_characters, entities[row]);
                if (slot < 0 || !transforms.TryResolve(entities[row], places[row], alpha, out var root)) continue;
                _seen[slot] = true;
                var texels = _texels.AsSpan(slot * CharacterTexels, CharacterTexels);
                WriteHead(world, transforms, alpha, characters[row], texels);
                var key = Vector3.Zero;
                var overrides = 0f;
                if (!rigs.IsEmpty)
                {
                    ref readonly var rig = ref rigs[row];
                    overrides = Math.Clamp(rig.Override, 0, 1);
                    key = Way(rig.KeyDirection, rig.FollowCamera, fromView);
                    texels[KeyTexel] = new Vector4(key, overrides);
                    texels[KeyLightTexel] = new Vector4(rig.KeyColor.LinearRgb * rig.KeyIlluminance, 0);
                    texels[RimTexel] = new Vector4(Way(rig.RimDirection, rig.FollowCamera, fromView), 0);
                    texels[RimLightTexel] = new Vector4(rig.RimColor.LinearRgb * rig.RimIlluminance, 0);
                    texels[FillTexel] = new Vector4(rig.FillColor.LinearRgb * rig.FillIntensity, 0);
                }
                var byKey = overrides >= KeyTakesShadow && key != Vector3.Zero;
                if (characters[row].OwnShadow && (byKey || mainSun >= 0))
                {
                    var scale = MathF.Max(root.Scale.X, MathF.Max(root.Scale.Y, root.Scale.Z));
                    var reach = MathF.Max(characters[row].Height, LeastHeight) * scale;
                    var middle = root.Position + Vector3.UnitY * (reach * MiddleShare);
                    _shadowsNear.Add(new AskedShadow(slot, middle, reach * SphereShare, byKey ? key : toward, byKey ? FromKey : FromSun),
                        Vector3.Distance(middle, camera.Eye), hasPlace: _tileOf[slot] >= 0);
                }
            }
        }
        Array.Fill(_tileOf, -1);
        foreach (ref readonly var shadow in _shadowsNear.Take(MostTiles))
        {
            WriteOwnShadow(_texels.AsSpan(shadow.Slot * CharacterTexels, CharacterTexels), _tiles, shadow.Middle, shadow.Radius, shadow.Toward, shadow.From);
            _tileOf[shadow.Slot] = _tiles;
            _tileCharacter[_tiles++] = shadow.Slot;
        }
        for (var slot = 0; slot < MostCharacters; slot++)
            if (!_seen[slot]) _characters[slot] = EntityId.None;
        var lineScale = height / LineHeight;
        LineArt = settings.LineArt && settings.LineWidth > 0 && settings.LineStrength > 0;
        LineReach = MathF.Max(MathF.Floor(settings.MaxLineWidth * lineScale + 0.5f), 1);
        var header = MemoryMarshal.Cast<byte, Vector4>(_block.AsSpan(0, HeaderBytes));
        header[0] = new Vector4(MathF.Max(settings.Bands, 0), MathF.Max(settings.Floor, 0), settings.OwnTonemap ? (float)settings.Tonemap : -1, 0);
        header[1] = new Vector4(settings.LineWidth * lineScale, MathF.Max(settings.LineDepth, Least.Near), MathF.Max(settings.LineCrease, 0),
            Math.Clamp(settings.LineStrength, 0, 1));
        header[2] = new Vector4(settings.LineColor.LinearRgb, settings.MaxLineWidth * lineScale);
        header[3] = new Vector4(night, mainSun, 0, 0);
        MemoryMarshal.AsBytes(_texels.AsSpan()).CopyTo(_block.AsSpan(HeaderBytes));
        _device.UpdateBuffer<byte>(_blockBuffer, 0, _block);
        if (_tiles == 0 || _atlas != _placeholder) return;
        _atlas = _device.CreateTexture(new TextureDesc
        {
            Width = TileSide * TilesAcross, Height = TileSide * TilesAcross, Format = Format.Depth32Float, Usage = Usage.RenderTarget | Usage.Sampled,
        }, default, "3D toon atlas");
        AtlasMade = true;
    }

    /// <summary>The brightest sun, its index among the lights as <see cref="LightList"/> lists them, and its way toward
    /// it; and how far into the night the sky is: by its sun's height, or all the way under a moon without one.</summary>
    private static (int Index, Vector3 Toward, float Night) MainSun(GameWorld world, Transforms3D transforms, float alpha)
    {
        var (index, brightest, toward) = (-1, 0f, Vector3.UnitY);
        var (day, sun, moon) = (0f, false, false);
        var at = 0;
        foreach (var chunk in world.Entities.Query<Core.Spatial.Transform3D, DirectionalLight3D>())
        {
            var places = chunk.Column<Core.Spatial.Transform3D>(0);
            var lights = chunk.Column<DirectionalLight3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < lights.Length; row++)
            {
                if (!transforms.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                ref readonly var light = ref lights[row];
                var shines = Color.Luminance(light.Color.LinearRgb) * light.Illuminance;
                if (shines > brightest) (index, brightest, toward) = (at, shines, -placed.Forward);
                if (light.Body == CelestialBody3D.Sun)
                {
                    sun = true;
                    day = MathF.Max(day, SmoothStep(NightFrom, DayFrom, -placed.Forward.Y));
                }
                moon |= light.Body == CelestialBody3D.Moon;
                at++;
            }
        }
        return (index, toward, sun ? 1 - day : moon ? 1 : 0);
    }

    /// <summary>A character's head as toon.fxs reads it: its ellipsoid's axes in the world, from its middle, and its
    /// radii; none where it has no head bone placed.</summary>
    private static void WriteHead(GameWorld world, Transforms3D transforms, float alpha, in ToonCharacter3D character, Span<Vector4> texels)
    {
        if (character.Head.IsNone || !world.Entities.IsAlive(character.Head)) return;
        ref var local = ref world.Entities.Find<Core.Spatial.Transform3D>(character.Head);
        if (Unsafe.IsNullRef(ref local) || !transforms.TryResolve(character.Head, local, alpha, out var head)) return;
        var matrix = head.Matrix;
        var middle = Vector3.Transform(character.HeadCenter, matrix);
        Span<Vector3> axes = [Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ];
        Span<float> radii = [character.HeadRadii.X, character.HeadRadii.Y, character.HeadRadii.Z];
        for (var axis = 0; axis < 3; axis++)
        {
            var way = Vector3.TransformNormal(Vector3.Transform(axes[axis], character.HeadRotation), matrix);
            var length = way.Length();
            if (!(length > 0)) return;
            way /= length;
            texels[SideTexel + axis] = new Vector4(way, -Vector3.Dot(way, middle));
            radii[axis] *= length;
        }
        texels[RadiiTexel] = new Vector4(radii[0], radii[1], radii[2], 1);
    }

    /// <summary>An own shadow's rows into tile <paramref name="tile"/>, over the sphere of <paramref name="radius"/>
    /// round <paramref name="middle"/>, seen from a light <paramref name="toward"/>; its place across snapped to a texel
    /// so that its edges stand still as the character moves.</summary>
    private static void WriteOwnShadow(Span<Vector4> texels, int tile, Vector3 middle, float radius, Vector3 toward, float from)
    {
        var along = -Vector3.Normalize(toward);
        var helper = Axes.Beside(along);
        var across = Vector3.Normalize(Vector3.Cross(helper, along));
        var down = Vector3.Cross(along, across);
        var texel = 2 * radius / TileSide;
        var left = MathF.Round(Vector3.Dot(across, middle) / texel) * texel - radius;
        var top = MathF.Round(Vector3.Dot(down, middle) / texel) * texel - radius;
        var near = Vector3.Dot(along, middle) - radius;
        texels[ShadowXTexel] = new Vector4(across / texel, -left / texel);
        texels[ShadowYTexel] = new Vector4(down / texel, -top / texel);
        texels[ShadowZTexel] = new Vector4(along / (2 * radius), -near / (2 * radius));
        texels[TileTexel] = new Vector4(tile % TilesAcross * TileSide, tile / TilesAcross * TileSide, TileSide, from);
    }

    private static Vector3 Way(Vector3 way, bool inView, in Matrix4x4 fromView)
    {
        var world = inView ? Vector3.TransformNormal(way, fromView) : way;
        return world.LengthSquared() > 0 ? Vector3.Normalize(world) : Vector3.UnitY;
    }

    /// <summary>Starts the frame's draws for <paramref name="camera"/>, of the layers <paramref name="layers"/>, from the pool's vertices
    /// <paramref name="vertices"/>.</summary>
    public void Begin(in CameraView3D camera, uint layers, GpuBuffer vertices)
    {
        (_count, OutlineCount, InViewCount, _layers, _vertices, _camera) = (0, 0, 0, layers, vertices, camera);
        CameraView3D.Planes(camera.ViewProjection, _frustum);
    }

    /// <summary>An instance's toon surfaces, those with outlines where it is in view and those of a character that casts
    /// its own shadow.</summary>
    public void Offer(GeometryPool.ToonDraw3D[] surfaces, in GpuInstance gpu)
    {
        if ((gpu.Layers & _layers) == 0 || !gpu.SeenSoFar(_camera)) return;
        var character = (gpu.Flags & GpuScene.CharacterMask) >> GpuScene.CharacterShift;
        var shadowed = character is > 0 and <= MostCharacters && _tileOf[character - 1] >= 0;
        var seen = InView(gpu.Sphere);
        if (seen) InViewCount++;
        var flags = (gpu.Flags & (uint)InstanceFlags.Mirrored) != 0 ? MirroredFlag : 0;
        foreach (var surface in surfaces)
        {
            var outlined = surface.Outlined && seen;
            if (!outlined && !(shadowed && surface.CastsOwnShadow)) continue;
            if (_count == _draws.Length) Array.Resize(ref _draws, _draws.Length * 2);
            _draws[_count++] = new Draw
            {
                WorldX = gpu.WorldX, WorldY = gpu.WorldY, WorldZ = gpu.WorldZ, PreviousX = gpu.PreviousX, PreviousY = gpu.PreviousY, PreviousZ = gpu.PreviousZ,
                Material = gpu.Material != GpuConstants.NoMaterial ? gpu.Material : surface.Material, FirstIndex = (uint)surface.FirstIndex, IndexCount = (uint)surface.IndexCount,
                VertexBase = gpu.VertexBase, PreviousVertexBase = gpu.PreviousVertexBase, Character = character,
                Flags = flags, Outlined = outlined, Shadowed = shadowed && surface.CastsOwnShadow,
            };
            if (outlined) OutlineCount++;
        }
    }

    /// <summary>Every draw's numbers written to the GPU.</summary>
    public void Finish()
    {
        if (_count == 0) return;
        if (_count > _capacity)
        {
            if (!_drawBuffer.IsNone) _device.Destroy(_drawBuffer);
            _capacity = (int)BitOperations.RoundUpToPowerOf2((uint)_count);
            _drawBuffer = _device.CreateBuffer(BufferKind.Uniform, (uint)(_capacity * SlotBytes), true, "3D toon draws");
            _blocks = new byte[_capacity * SlotBytes];
        }
        for (var at = 0; at < _count; at++)
        {
            ref readonly var draw = ref _draws[at];
            var block = new DrawBlock
            {
                WorldX = draw.WorldX, WorldY = draw.WorldY, WorldZ = draw.WorldZ, PreviousX = draw.PreviousX, PreviousY = draw.PreviousY,
                PreviousZ = draw.PreviousZ, Lens = _lens, Material = draw.Material, Flags = draw.Flags, Character = draw.Character,
            };
            if (draw.Shadowed)
            {
                var texels = _texels.AsSpan((int)(draw.Character - 1) * CharacterTexels, CharacterTexels);
                (block.ShadowX, block.ShadowY, block.ShadowZ) = (texels[ShadowXTexel], texels[ShadowYTexel], texels[ShadowZTexel]);
                block.Tile = new Vector4(0, 0, TileSide, 0);
            }
            MemoryMarshal.Write(_blocks.AsSpan(at * SlotBytes, Unsafe.SizeOf<DrawBlock>()), in block);
        }
        _device.UpdateBuffer<byte>(_drawBuffer, 0, _blocks.AsSpan(0, _count * SlotBytes));
    }

    /// <summary>The toon block and the atlas, as the lit passes read them.</summary>
    public void Bind(CommandList list, Sampler point)
    {
        list.SetUniformBuffer(UniformSlot, _blockBuffer, 0, (uint)_block.Length);
        list.SetTexture(AtlasSlot, _atlas, point);
    }

    public void BindBlock(CommandList list) => list.SetUniformBuffer(UniformSlot, _blockBuffer, 0, (uint)_block.Length);

    /// <summary>The outlines' prepass or their shading set, for the frame's numbers to be bound after.</summary>
    public void UseOutlines(CommandList list, bool prepass, CutOuts3D cutOuts) => list.SetPipeline(prepass ? cutOuts.For(CutOutPass3D.Outline, _lit!.OutlinePrepass) : _lit!.Outline);

    /// <summary>The outlines, their pass begun, their pipeline set and the frame's numbers and corners bound.</summary>
    public void DrawOutlines(CommandList list)
    {
        for (var at = 0; at < _count; at++)
            if (_draws[at].Outlined) DrawOne(list, at);
    }

    /// <summary>The own shadows' pass begun, the atlas cleared, and their pipeline set.</summary>
    public void BeginShadows(CommandList list, CutOuts3D cutOuts)
    {
        list.BeginPass(new PassDesc { ColorCount = 0, Depth = new DepthAttachment { Texture = _atlas, Load = LoadOp.Clear, ClearDepth = 1 } });
        list.SetPipeline(cutOuts.For(CutOutPass3D.OwnShadow, _lit!.OwnShadow));
    }

    /// <summary>The own shadows, each into its tile, the view, pictures and corners bound; the pass ended.</summary>
    public void DrawShadows(CommandList list)
    {
        for (var tile = 0; tile < _tiles; tile++)
        {
            list.SetViewport(new Viewport(tile % TilesAcross * TileSide, tile / TilesAcross * TileSide, TileSide, TileSide));
            var character = (uint)_tileCharacter[tile] + 1;
            for (var at = 0; at < _count; at++)
                if (_draws[at].Shadowed && _draws[at].Character == character) DrawOne(list, at);
        }
        list.EndPass();
    }

    private void DrawOne(CommandList list, int at)
    {
        ref readonly var draw = ref _draws[at];
        list.SetUniformBuffer(DrawSlot, _drawBuffer, (uint)(at * SlotBytes), SlotBytes);
        list.SetVertexBuffer(0, _vertices, draw.VertexBase * VertexStride);
        list.SetVertexBuffer(1, _vertices, draw.PreviousVertexBase * VertexStride);
        list.DrawIndexed(draw.IndexCount, 1, draw.FirstIndex, 0);
    }

    public void UseLineArt(CommandList list) => list.SetPipeline(_lineArt);

    /// <summary>The line art over the toon pixels of the frame's light, read and written in place: its pipeline set,
    /// the view and lighting bound.</summary>
    public void DrawLineArt(CommandList list, Texture depth, Texture normals, Texture light, Sampler point, uint width, uint height, uint group)
    {
        BindBlock(list);
        list.SetTexture(0, depth, point);
        list.SetTexture(1, normals, point);
        list.SetStorageTexture(0, light);
        list.Dispatch(ThreadGroups.For(width, group), ThreadGroups.For(height, group));
    }

    private bool InView(Vector4 sphere)
    {
        foreach (var plane in _frustum)
            if (plane.X * sphere.X + plane.Y * sphere.Y + plane.Z * sphere.Z + plane.W < -sphere.W) return false;
        return true;
    }

    private static float SmoothStep(float low, float high, float value)
    {
        var t = Math.Clamp((value - low) / (high - low), 0, 1);
        return t * t * (3 - 2 * t);
    }

    public void Dispose()
    {
        if (!_lineArt.IsNone) _device.Destroy(_lineArt);
        if (!_drawBuffer.IsNone) _device.Destroy(_drawBuffer);
        _device.Destroy(_blockBuffer);
        if (_atlas != _placeholder) _device.Destroy(_atlas);
        _device.Destroy(_placeholder);
    }
}
