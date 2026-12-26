// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>A picture as the world's sky: seen behind everything, mirrored by what is smooth, and lighting every surface, probe and fog as a
/// <see cref="Sky3D"/> does, which it stands in for where a world has both. The picture holds all that is seen from one place, as wide as it
/// goes round and as high as from straight down to straight up, twice as wide as high: what a <c>.hdr</c> of a real sky is, whose light goes
/// past white. One entity of the world has it, and there is no air: distant things are seen as they are, but for the world's fog.</summary>
[Component(Name = "SkyPicture3D", SnakeCaseFields = true)]
public struct SkyPicture3D
{
    /// <summary>The picture; none for no sky of a picture.</summary>
    public Handle<Picture> Picture;
    /// <summary>How bright a one of the picture is: about 5000 for a clear day's sky, some hundred for a room.</summary>
    [Usual(1, 20_000, IsCurved = true), Unit("cd/m²")] public float Luminance = 5000;
    /// <summary>Multiplied into the picture.</summary>
    public Color Tint = Color.White;
    /// <summary>How far it is turned about the world's up. At nought the picture's middle is what is seen along -z, its right half to the right
    /// of it.</summary>
    [Usual(-MathF.PI, MathF.PI), Unit("°")] public float Turn;
    /// <summary>How bright any part of it lights the world at most, as so many ones of the picture; nought for as
    /// bright as it is, up to the 60 000 cd/m² that what lights a world is kept to. The sun in a picture is thousands of them: held to this it is seen, and a <see cref="DirectionalLight3D"/> of the same way lights in its place, with
    /// shadows. <see cref="SkyPictures.SunOf"/> says which way and how brightly.</summary>
    [Usual(0, 1000, IsCurved = true), Unit("x")] public float BrightestLight = 20;

    public SkyPicture3D() { }

    /// <summary><paramref name="picture"/> as the sky.</summary>
    public static SkyPicture3D Of(Handle<Picture> picture) => new() { Picture = picture };
}
