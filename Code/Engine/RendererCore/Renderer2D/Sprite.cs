// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>Which part of a texture a sprite shows, from nought to one across and down: past one repeats it, where its
/// texture repeats.</summary>
public struct Region
{
    public float U0, V0, U1 = 1, V1 = 1;

    public Region() { }

    public Region(float u0, float v0, float u1, float v1) => (U0, V0, U1, V1) = (u0, v0, u1, v1);

    public static Region Full => new();

    /// <summary>A box of a sheet <paramref name="sheetWidth"/> by <paramref name="sheetHeight"/> texels, in texels.</summary>
    public static Region FromPixels(float x, float y, float width, float height, float sheetWidth, float sheetHeight) =>
        new(x / sheetWidth, y / sheetHeight, (x + width) / sheetWidth, (y + height) / sheetHeight);

    /// <summary>The texture <paramref name="across"/> times across and <paramref name="down"/> times down.</summary>
    public static Region Repeated(float across, float down) => new(0, 0, across, down);

    /// <summary>Cell <paramref name="index"/> of a grid <paramref name="columns"/> by <paramref name="rows"/>, counted
    /// across and then down.</summary>
    public static Region Cell(uint index, uint columns, uint rows)
    {
        var across = Math.Max(columns, 1);
        var down = Math.Max(rows, 1);
        var cellWidth = 1f / across;
        var cellHeight = 1f / down;
        var x = index % across * cellWidth;
        var y = index / across % down * cellHeight;
        return new(x, y, x + cellWidth, y + cellHeight);
    }

    public readonly Region FlippedX() => new(U1, V0, U0, V1);
    public readonly Region FlippedY() => new(U0, V1, U1, V0);
}

/// <summary>How a sprite's colour goes onto what is under it.</summary>
public enum SpriteBlend : byte { Alpha, Additive, Subtractive, Multiply }

/// <summary>A picture on a <see cref="Transform2D"/>: a region of a texture, or of the white texel for none, tinted,
/// sized in world units and turned about its pivot. Sorted back to front by <see cref="SortLayer"/>, then
/// <see cref="SortOrder"/>; what shares a layer, an order, a blend, a material and a texture is one draw.</summary>
/// <remarks>Beside an <see cref="AnimatedSprite2D"/> the picture, its size, its middle and how it is mirrored are those of the frame that is played.</remarks>
[Component(Name = "Sprite", SnakeCaseFields = true)]
[GraphNode("Sprite", "Drawing", Icon = "picture", Words = "image colour tint flip")]
public struct Sprite2D
{
    [UnusedBeside(typeof(AnimatedSprite2D))] public TextureId Texture;
    public Color Tint = Color.White;
    [UnusedBeside(typeof(AnimatedSprite2D))] public Region Region = Region.Full;
    /// <summary>World units; nought is the region's width in texels.</summary>
    [UnusedBeside(typeof(AnimatedSprite2D))] public float Width;
    /// <summary>World units; nought is the region's height in texels.</summary>
    [UnusedBeside(typeof(AnimatedSprite2D))] public float Height;
    /// <summary>The point of it, from nought to one across and down, that sits on its transform.</summary>
    [UnusedBeside(typeof(AnimatedSprite2D))] public float PivotX = 0.5f, PivotY = 0.5f;
    [SavedAs("layer")] public short SortLayer;
    public bool Visible = true;
    /// <summary>The render layers it is on: a camera draws it where its cull mask has one of them.</summary>
    [LayersOf(Core.Project.LayerKind.Render2D)] public uint RenderLayers = 1;
    public SpriteBlend Blend;
    /// <summary>What draws it otherwise than plainly: a shader of the game's, a tint, a blend that goes before its own.</summary>
    public Handle<Material2D> Material;
    /// <summary>Mirrored left to right.</summary>
    [SavedAs("flip_h"), UnusedBeside(typeof(AnimatedSprite2D))] public bool FlipX;
    /// <summary>Mirrored top to bottom.</summary>
    [SavedAs("flip_v"), UnusedBeside(typeof(AnimatedSprite2D))] public bool FlipY;
    /// <summary>Sorted between the layer and the texture.</summary>
    [SavedAs("order")] public float SortOrder;

    public Sprite2D() { }

    /// <summary>A whole texture.</summary>
    public static Sprite2D Of(TextureId texture) => new() { Texture = texture };

    /// <summary>A rectangle of one colour: no texture, so no artwork and no second pipeline.</summary>
    public static Sprite2D Solid(Color color, float width, float height) => new() { Tint = color, Width = width, Height = height };

    /// <summary>The region it shows, mirrored as it says.</summary>
    public readonly Region ShownRegion
    {
        get
        {
            var region = Region;
            if (FlipX) region = region.FlippedX();
            if (FlipY) region = region.FlippedY();
            return region;
        }
    }

    /// <summary>Its size in world units before its transform, on a texture <paramref name="textureWidth"/> by
    /// <paramref name="textureHeight"/> texels.</summary>
    public readonly Vector2 SizeOn(uint textureWidth, uint textureHeight) => new(
        Width != 0 ? Width : MathF.Abs(Region.U1 - Region.U0) * textureWidth,
        Height != 0 ? Height : MathF.Abs(Region.V1 - Region.V0) * textureHeight);
}
