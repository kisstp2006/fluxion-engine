// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Renderer3D;

/// <summary>Records kept in textures of floats, four floats a texel: what the shaders read by a texel's name.</summary>
internal static class TexelRecords
{
    public const int FloatsPerTexel = 4;

    public static void Put(this Span<float> record, int texel, Vector4 value) => value.CopyTo(record[(texel * FloatsPerTexel)..]);

    public static void Put(this Span<float> record, int texel, Vector3 xyz, float w) => record.Put(texel, new Vector4(xyz, w));

    public static void Put(this Span<float> record, int texel, float x, float y, float z, float w) => record.Put(texel, new Vector4(x, y, z, w));

    public static Vector4 Get(this ReadOnlySpan<float> record, int texel) => new(record.Slice(texel * FloatsPerTexel, FloatsPerTexel));
}

/// <summary>A material's texels; look.fxs has the same names and says what each holds.</summary>
internal static class MaterialTexel
{
    public const int
        Color = 0,
        Details = 1,
        Metal = 2,
        Maps = 3,
        Emission = 4,
        Specular = 5,
        Coat = 6,
        CoatMaps = 7,
        Sheen = 8,
        SheenMaps = 9,
        Attenuation = 10,
        Thickness = 11,
        Film = 12,
        Anisotropy = 13,
        Placing = 14,
        Turn = 15,
        Subsurface = 16,
        SubsurfaceColor = 17,
        Through = 18,
        ThroughMaps = 19,
        OpenBase = 20,
        OpenSpecular = 21,
        OpenCoat = 22,
        OpenCoatMore = 23,
        OpenFuzz = 24,
        OpenFilm = 25,
        OpenTransmission = 26,
        OpenMedium = 27,
        OpenScatter = 28,
        OpenTurn = 29,
        OpenMaps = 30,
        Reach = 37,
        Relief = 38,
        Cut = 39,
        Surface = 47,
        SurfaceValues = 48,
        ToonShade = 20,
        ToonShift = 21,
        ToonRim = 22,
        ToonMatcap = 23,
        ToonRimColor = 24,
        ToonOutline = 25,
        ToonOutlineColor = 26,
        ToonAnimation = 27,
        ToonMaps = 28,
        ToonHighlight = 29,
        ToonRing = 30,
        ToonLine = 31,
        ToonFace = 32;
}

/// <summary>A light's texels; lights.fxs has the same names and says what each holds.</summary>
internal static class LightTexel
{
    public const int
        Place = 0,
        Way = 1,
        Color = 2,
        Shape = 3,
        Right = 4,
        Up = 5,
        Soft = 6,
        Shadow = 7;
}

/// <summary>A decal's texels; decals.fxs has the same names and says what each holds.</summary>
internal static class DecalTexel
{
    public const int
        X = 0,
        Y = 1,
        Z = 2,
        Color = 3,
        Maps = 4,
        Surface = 5,
        Emission = 6,
        Blends = 7;
}
