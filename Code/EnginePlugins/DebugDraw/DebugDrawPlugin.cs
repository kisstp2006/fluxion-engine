// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Plugins;
using Fluxion.Core.World;
using Fluxion.DebugDraw;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.DebugDraw;

/// <summary>Debug drawing over the game. Turned on by <c>"DebugDraw"</c> in <c>plugins.enabled</c>; a world's
/// <see cref="DebugDrawing"/> is what draws.</summary>
[Plugin("Debug Draw", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Lines, shapes and text in the world and on the screen, messages that fade, and the engine's views of colliders, bodies, transforms, sprites, cameras and the frame's numbers.")]
[DependsOn(typeof(Renderer2DPlugin))]
public sealed class DebugDrawPlugin : GamePlugin;

/// <summary>Draws the running world's <see cref="DebugDrawing"/> over the world and under the interface: the world's
/// shapes through its camera, the screen's in pixels.</summary>
public sealed class DebugGraphics : GameService
{
    private readonly GameApplication _application;
    private readonly Layer _layer;
    private Renderer? _renderer;

    public DebugGraphics(GameApplication application)
    {
        _application = application;
        _layer = new Layer(this);
    }

    /// <summary>What the last frame drew.</summary>
    public RenderStats Stats => _renderer?.Stats ?? default;

    protected override void Start()
    {
        if (_application.Graphics is not { } graphics) return;
        _renderer = new Renderer(graphics.Device, new RendererOptions(GraphicsDevice.ColorFormat));
        graphics.AddLayer(_layer);
    }

    protected override void WorldMade(GameWorld world) => world.ModuleOrAdd<DebugDrawing>();

    private void Render(in RenderTarget target)
    {
        if (_renderer is null) return;
        var into = new Target(target.Texture, target.Surface, default, target.Clear);
        var world = _application.State?.World;
        if (world is null || !world.TryGetModule<DebugDrawing>(out var debug) || !debug.Visible)
        {
            // The first layer clears the picture, whether or not it has anything to draw.
            if (target.Clear is not null) _renderer.Draw([], into, new View(Matrix4x4.Identity, target.Width, target.Height));
            return;
        }
        debug.Settle(target.Width, target.Height);
        var view = world.TryGetModule<Scene2D>(out var scene) ? scene.ViewOn(target.Width, target.Height) : View2D.Screen(target.Width, target.Height);
        _renderer.Draw([debug.Steps, debug.Frame], into, new View(view.Matrix, target.Width, target.Height));
    }

    protected override void Stop()
    {
        if (_renderer is not null) _application.Graphics?.RemoveLayer(_layer);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _renderer?.Dispose();
    }

    private sealed class Layer(DebugGraphics debug) : RenderLayer
    {
        public override int Order => RenderOrder.Debug;
        public override void Render(GraphicsDevice graphics, in RenderTarget target) => debug.Render(target);
    }
}

/// <summary>Ages the frame's debug shapes and messages, before anything draws this frame.</summary>
[RunIn(Phase.Input, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
public sealed class BeginDebugFrame : GameSystem
{
    private DebugDrawing _debug = null!;

    protected override void OnAdded() => _debug = World.ModuleOrAdd<DebugDrawing>();

    protected override void Update() => _debug.BeginFrame(Time.Delta);
}

/// <summary>Ages the fixed steps' debug shapes, before a step draws.</summary>
[RunIn(Phase.Fixed, Band = SystemBand.EngineFirst)]
public sealed class BeginDebugStep : GameSystem
{
    private DebugDrawing _debug = null!;

    protected override void OnAdded() => _debug = World.ModuleOrAdd<DebugDrawing>();

    protected override void Update() => _debug.BeginStep(Time.Delta);
}
