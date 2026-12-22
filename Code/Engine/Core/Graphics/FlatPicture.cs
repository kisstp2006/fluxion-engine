// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Rhi;

namespace Fluxion.Core.Graphics;

/// <summary>
/// The frame's flat layers (the 2D world, the interface, the tools) drawn into a picture of their own instead of the
/// window, so that a headset can show them on a screen in front of the player. The window shows the same picture, kept in
/// shape, over the 3D world. Made by <see cref="GraphicsDevice.DrawFlatApart"/>.
/// </summary>
public sealed class FlatPicture : IDisposable
{
    private const string ShaderResource = "Fluxion.Core.flat-picture.fxs";
    /// <summary>One triangle that covers the whole picture.</summary>
    private const uint CoveringVertices = 3;

    private readonly Device _device;
    private readonly CommandList _commands = new(capacity: 8);
    private readonly Pipeline _pipeline;
    private readonly Sampler _smooth;

    internal FlatPicture(GraphicsDevice graphics, uint width, uint height)
    {
        _device = graphics.Device;
        (Width, Height) = (width, height);
        Texture = _device.CreateTexture(new TextureDesc
        {
            Dimension = Dimension.D2, Width = width, Height = height, Format = GraphicsDevice.ColorFormat, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "flat layers");
        _smooth = _device.CreateSampler(new SamplerDesc());
        _pipeline = graphics.CreatePicturePipeline(typeof(FlatPicture).Assembly, ShaderResource, GraphicsDevice.ColorFormat, BlendState.Premultiplied);
    }

    /// <summary>The picture: sRGB colours already multiplied by their alpha, which says how much the layers cover.</summary>
    public Texture Texture { get; }
    public uint Width { get; }
    public uint Height { get; }

    /// <summary>Whether the flat layers are the whole game, as in a 2D game: the picture then starts from the game's clear
    /// colour and the window shows nothing else. False, it starts empty and lies over the 3D world.</summary>
    public bool Opaque { get; set; }

    /// <summary>The colour the first flat layer clears the picture to.</summary>
    internal Color4 ClearColor(in Color4 games) => Opaque ? games with { A = 1 } : new Color4(0, 0, 0, 0);

    /// <summary>The largest rectangle of the picture's shape centred in a window, in the window's pixels.</summary>
    public Viewport PlaceIn(uint windowWidth, uint windowHeight)
    {
        var scale = Math.Min((float)windowWidth / Width, (float)windowHeight / Height);
        var size = new Vector2(Width, Height) * scale;
        return new Viewport((windowWidth - size.X) / 2, (windowHeight - size.Y) / 2, size.X, size.Y);
    }

    /// <summary>The picture into the window: alone on black where it is <see cref="Opaque"/>, else over what is there.</summary>
    internal void Show(in RenderTarget window)
    {
        _commands.Clear();
        _commands.BeginPass((window with { Clear = Opaque ? Color4.Black : null }).Pass());
        _commands.SetViewport(PlaceIn(window.Width, window.Height));
        _commands.SetPipeline(_pipeline);
        _commands.SetTexture(0, Texture, _smooth);
        _commands.Draw(CoveringVertices);
        _commands.EndPass();
        _device.Submit(_commands);
    }

    public void Dispose()
    {
        _device.Destroy(_pipeline);
        _device.Destroy(_smooth);
        _device.Destroy(Texture);
    }
}
