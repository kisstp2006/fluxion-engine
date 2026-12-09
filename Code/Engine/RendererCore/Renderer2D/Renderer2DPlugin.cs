// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Application;
using Fluxion.Core.Plugins;
using Fluxion.Core.World;

namespace Fluxion.Renderer2D;

/// <summary>The 2D world drawn on the GPU: sprites, text, animations and tile maps through a camera. Turned on by
/// <c>"Renderer2D"</c> in <c>plugins.enabled</c>.</summary>
[Plugin("Renderer 2D", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Sprites, text, sprite animations and tile maps, drawn through a 2D camera in one instanced draw for each texture.")]
public sealed class Renderer2DPlugin : GamePlugin;

/// <summary>What the 2D world is drawn from and with: its textures, fonts and animations, held while the game runs,
/// and the layer that draws the running state's world. With no GPU - a server, a test - the textures keep their sizes
/// and nothing is drawn.</summary>
public sealed class Graphics2D : GameService
{
    private readonly GameApplication _application;

    public Graphics2D(GameApplication application)
    {
        _application = application;
        var device = application.Graphics?.Device;
        Textures = new Textures2D(device);
        Fonts = new Fonts2D(device);
        SpriteFrames = new SpriteFramesLibrary(Textures);
        if (application.Graphics is { } graphics) Renderer = new SpriteRenderer(this, graphics);
    }

    public Textures2D Textures { get; }
    public Fonts2D Fonts { get; }
    public SpriteFramesLibrary SpriteFrames { get; }
    /// <summary>The layer that draws the 2D world; null with no GPU.</summary>
    public SpriteRenderer? Renderer { get; }

    /// <summary>The world being drawn: the running state's.</summary>
    internal GameWorld? World => _application.State?.World;

    protected override void Start()
    {
        if (Renderer is not null) _application.Graphics!.AddLayer(Renderer);
    }

    protected override void WorldMade(GameWorld world)
    {
        var scene = world.ModuleOrAdd<Scene2D>();
        scene.Library = this;
        world.ModuleOrAdd<Texts2D>();
        Fit(scene);
    }

    protected override void Update()
    {
        if (World is { } world && world.TryGetModule<Scene2D>(out var scene)) Fit(scene);
    }

    /// <summary>The picture's size, for the systems that place things by it before it is drawn.</summary>
    private void Fit(Scene2D scene)
    {
        if (_application.Graphics is { } graphics) (scene.Width, scene.Height) = (graphics.Width, graphics.Height);
        else if (_application.Window is { } window) (scene.Width, scene.Height) = window.FramebufferSize;
    }

    protected override void Stop() => _application.Graphics?.RemoveLayer(Renderer!);

    protected override void Dispose(bool disposing)
    {
        if (!disposing) return;
        Renderer?.Dispose();
        Fonts.Dispose();
        Textures.Dispose();
    }
}
