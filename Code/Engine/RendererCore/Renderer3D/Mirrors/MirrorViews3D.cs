// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The world's flat mirrors (<see cref="Mirror3D"/>) as the eyes of <paramref name="owner"/> see them: for each glass and each
/// eye a renderer that draws, in the middle of the eye's frame, once its shadows and its light from everywhere are there and before its
/// glass is, what the glass shows it. The renderers see no mirrors themselves, so that two that face each other end there.</summary>
internal sealed class MirrorViews3D(SceneRenderer3D owner, ResourceManager resources) : IDisposable
{
    private const string LightPass = "mirror-glass", DepthPass = "mirror-glass-prepass";

    /// <summary>What a glass shows one eye.</summary>
    private sealed class View(SceneRenderer3D renderer, GpuBuffer block)
    {
        public readonly SceneRenderer3D Renderer = renderer;
        public readonly GpuBuffer Block = block;
        /// <summary>The glass a frame before it is drawn again, and the last frame its eye saw it in.</summary>
        public MirrorGlass3D Before;
        public long SeenFrame;
    }

    /// <summary>A glass the eye being drawn sees, and how it sees through it.</summary>
    private readonly record struct Seen(View View, MirroredCamera3D Camera, uint Width, uint Height);

    private readonly Dictionary<(EntityId Mirror, bool SecondEye), View> _views = [];
    private readonly List<Seen> _seen = [];
    private readonly List<(EntityId Mirror, bool SecondEye)> _gone = [];
    private readonly HashSet<EntityId> _there = [];
    private Pipeline _depth, _light;
    private long _frame;
    /// <summary>The renderer of the next glass that is seen, made while there is one no eye has seen, so that it is there by then.</summary>
    private NextRenderer3D? _next;

    /// <summary>Whether the eye being drawn sees a mirror.</summary>
    public bool Any => _seen.Count > 0;

    /// <summary>How many views of mirrors there are, and how many of them the last eye drawn saw, for the tests.</summary>
    internal (int Kept, int Drawn) Count => (_views.Count, _seen.Count);

    /// <summary>The renderers of what the mirrors show, for the tests.</summary>
    internal IEnumerable<SceneRenderer3D> Renderers => _views.Values.Select(view => view.Renderer);

    /// <summary>Finds the mirrors <paramref name="camera"/> sees, before the passes of its frame are chosen, and lets go of the views of
    /// those that are there no longer. Where the frame does not show the world lit, they are not <paramref name="shown"/>.</summary>
    public void Find(GraphicsDevice graphics, GameWorld world, Transforms3D transforms, in CameraView3D camera, in Camera3D lens, Entity viewer, bool secondEye, bool shown)
    {
        if (!secondEye) _frame++;
        _seen.Clear();
        _there.Clear();
        foreach (var chunk in world.Entities.Query<Transform3D, Mirror3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var mirrors = chunk.Column<Mirror3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < mirrors.Length; row++)
            {
                ref readonly var mirror = ref mirrors[row];
                if (!mirror.Enabled || !transforms.TryResolve(entities[row], places[row], world.Time.Alpha, out var placed)) continue;
                _there.Add(entities[row]);
                var glass = MirrorGlass3D.Of(mirror, placed);
                if (!shown || !glass.TrySee(camera, out var part)) continue;
                if (!_views.TryGetValue((entities[row], secondEye), out var view)) _views[(entities[row], secondEye)] = view = Make(graphics);
                var height = Math.Max(mirror.PixelsHigh, 1);
                _seen.Add(new Seen(view, glass.CameraOf(mirror, camera.Eye, lens, part, viewer), Math.Max((uint)MathF.Round(height * glass.Half.X / glass.Half.Y), 1), height));
                Write(view, glass, part, mirror.Tint.LinearRgb);
            }
        }
        HaveNextReady(graphics, secondEye);
        if (_views.Count == 0) return;
        foreach (var key in _views.Keys)
            if (!_there.Contains(key.Mirror)) _gone.Add(key);
        foreach (var key in _gone) Remove(key);
        _gone.Clear();
    }

    private void Write(View view, in MirrorGlass3D glass, Vector4 part, Vector3 tint)
    {
        // One not seen in the frame before was nowhere else then.
        var before = view.SeenFrame == _frame - 1 ? view.Before : glass;
        Span<MirrorGlassBlock> block =
        [
            new()
            {
                Middle = new Vector4(glass.Middle, 1), Across = new Vector4(glass.Across, 0), Up = new Vector4(glass.Up, 0),
                PreviousMiddle = new Vector4(before.Middle, 1), PreviousAcross = new Vector4(before.Across, 0), PreviousUp = new Vector4(before.Up, 0),
                Seen = part, Tint = new Vector4(tint, 1),
            },
        ];
        owner.Device.UpdateBuffer<MirrorGlassBlock>(view.Block, 0, block);
        if (view.SeenFrame != _frame - 1) view.Renderer.StartOver();
        (view.Before, view.SeenFrame) = (glass, _frame);
    }

    /// <summary>Goes on with the renderer of a glass the eye has yet to see; with no mirror left there is none.</summary>
    private void HaveNextReady(GraphicsDevice graphics, bool secondEye)
    {
        foreach (var mirror in _there)
            if (!_views.ContainsKey((mirror, secondEye)))
            {
                Next(graphics).GoOn();
                return;
            }
        if (_there.Count > 0) return;
        _next?.Dispose();
        _next = null;
    }

    private NextRenderer3D Next(GraphicsDevice graphics) => _next ??= new(owner, () => new SceneRenderer3D(graphics, resources, owner.Path, owner, mirrors: true));

    private View Make(GraphicsDevice graphics)
    {
        if (_depth.IsNone) (_depth, _light) = owner.MakeGlass(DepthPass, LightPass);
        return new View(Next(graphics).Take(),
            owner.Device.CreateBuffer(BufferKind.Uniform, (nuint)MirrorGlassBlock.Size, true, "3D mirror glass"));
    }

    /// <summary>Draws what the glasses found show, into the light each of their renderers holds.</summary>
    public void Render(GraphicsDevice graphics, GameWorld world)
    {
        foreach (var (view, camera, width, height) in _seen) view.Renderer.DrawMirrored(graphics, world, camera, width, height);
    }

    /// <summary>The glasses' depth, normals and motion, or, with <paramref name="shown"/> to read it with, the light they show, into the
    /// pass that <paramref name="bindView"/>'s frame has begun.</summary>
    public void DrawGlass(CommandList list, Action<CommandList> bindView, Sampler? shown = null)
    {
        list.SetPipeline(shown is null ? _depth : _light);
        bindView(list);
        foreach (var (view, _, _, _) in _seen)
        {
            list.SetUniformBuffer(1, view.Block, 0, (uint)MirrorGlassBlock.Size);
            if (shown is { } sampler) list.SetTexture(0, view.Renderer.GatheredLight, sampler);
            list.Draw(6);
        }
    }

    private void Remove((EntityId, bool) key)
    {
        _views.Remove(key, out var view);
        view!.Renderer.Dispose();
        owner.Device.Destroy(view.Block);
    }

    /// <summary>Lets go of what the second eye saw, once there is none.</summary>
    public void ReleaseSecondEye()
    {
        foreach (var key in _views.Keys)
            if (key.SecondEye) _gone.Add(key);
        foreach (var key in _gone) Remove(key);
        _gone.Clear();
    }

    /// <summary>Lets go of all of it: another world is drawn, whose entities have the same ids.</summary>
    public void RemoveAll()
    {
        _seen.Clear();
        foreach (var key in _views.Keys.ToList()) Remove(key);
    }

    public void Dispose()
    {
        RemoveAll();
        _next?.Dispose();
        if (!_depth.IsNone) owner.Device.Destroy(_depth);
        if (!_light.IsNone) owner.Device.Destroy(_light);
    }
}
