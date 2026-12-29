// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Fluxion.Rhi;

namespace Fluxion.Core.Graphics;

/// <summary>A colour as a game writes it: red, green, blue and alpha from nought to one, the colour channels stored with
/// the sRGB curve, as a picture's bytes are and as the GPU blends them. <see cref="Oklch"/> and <see cref="FromLinear"/>
/// take linear light and store it so.</summary>
public record struct Color
{
    public float R, G, B, A;

    public Color(float r, float g, float b, float a = 1) => (R, G, B, A) = (r, g, b, a);

    private const float ByteScale = 1f / 255;
    private const float DegreesToRadians = MathF.PI / 180;
    // The sRGB transfer curve.
    private const float LinearEnd = 0.0031308f;
    private const float LinearSlope = 12.92f;
    private const float CurveScale = 1.055f;
    private const float CurveOffset = 0.055f;
    private const float CurvePower = 2.4f;
    private static readonly Vector3 LuminanceWeights = new(0.2126f, 0.7152f, 0.0722f);

    public static Color Transparent => new(0, 0, 0, 0);
    public static Color Black => new(0, 0, 0);
    public static Color White => new(1, 1, 1);
    public static Color Red => new(1, 0, 0);
    public static Color Green => new(0, 1, 0);
    public static Color Blue => new(0, 0, 1);
    public static Color Yellow => new(1, 1, 0);

    /// <summary><c>0xRRGGBB</c>, opaque.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color Hex(uint value) => new(((value >> 16) & 0xFF) * ByteScale, ((value >> 8) & 0xFF) * ByteScale, (value & 0xFF) * ByteScale);

    /// <summary><c>0xRRGGBBAA</c>: the alpha last, as in CSS.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Color Hexa(uint value) =>
        new(((value >> 24) & 0xFF) * ByteScale, ((value >> 16) & 0xFF) * ByteScale, ((value >> 8) & 0xFF) * ByteScale, (value & 0xFF) * ByteScale);

    private const int HexDigits = 6, HexaDigits = 8;

    /// <summary><c>#rrggbb</c>, opaque, or <c>#rrggbbaa</c>; the <c>#</c> may be left out.</summary>
    public static bool TryParse(string? text, out Color color)
    {
        color = default;
        var digits = text.AsSpan().Trim().TrimStart('#');
        if (digits.Length is not (HexDigits or HexaDigits) || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)) return false;
        color = digits.Length == HexDigits ? Hex(value) : Hexa(value);
        return true;
    }

    /// <summary><c>#rrggbb</c>, with the alpha after it where it is not opaque: what <see cref="TryParse"/> reads.</summary>
    public readonly string ToHex()
    {
        Span<char> hex = stackalloc char[LongestHex];
        return new string(hex[..WriteHex(hex)]);
    }

    /// <summary>How many characters <see cref="WriteHex"/> writes at most.</summary>
    public const int LongestHex = 9;

    /// <summary>The same as <see cref="ToHex"/> into <paramref name="hex"/>, without taking memory. How many characters it is.</summary>
    public readonly int WriteHex(Span<char> hex)
    {
        static int Byte(float channel) => (int)MathF.Round(Math.Clamp(channel, 0, 1) * byte.MaxValue);
        var alpha = Byte(A);
        var isOpaque = alpha == byte.MaxValue;
        var number = (uint)(Byte(R) << 16 | Byte(G) << 8 | Byte(B));
        hex[0] = '#';
        return 1 + ((isOpaque ? number : number << 8 | (uint)alpha).TryFormat(hex[1..], out var written, isOpaque ? "x6" : "x8") ? written : 0);
    }

    /// <summary>Linear light, stored with the sRGB curve.</summary>
    public static Color FromLinear(float r, float g, float b, float a = 1) => new(Encode(r), Encode(g), Encode(b), a);

    /// <summary>OKLCH: perceived lightness, chroma and hue in degrees, which keeps colours of one lightness looking as
    /// light as each other.</summary>
    public static Color Oklch(float lightness, float chroma, float hueDegrees)
    {
        var hue = hueDegrees * DegreesToRadians;
        return Oklab(lightness, chroma * MathF.Cos(hue), chroma * MathF.Sin(hue));
    }

    /// <summary>OKLab, Björn Ottosson's: to cone responses, cubed, then into linear sRGB.</summary>
    public static Color Oklab(float lightness, float greenRed, float blueYellow)
    {
        var longCone = lightness + 0.3963377774f * greenRed + 0.2158037573f * blueYellow;
        var mediumCone = lightness - 0.1055613458f * greenRed - 0.0638541728f * blueYellow;
        var shortCone = lightness - 0.0894841775f * greenRed - 1.2914855480f * blueYellow;
        var l3 = longCone * longCone * longCone;
        var m3 = mediumCone * mediumCone * mediumCone;
        var s3 = shortCone * shortCone * shortCone;
        return FromLinear(
            4.0767416621f * l3 - 3.3077115913f * m3 + 0.2309699292f * s3,
            -1.2684380046f * l3 + 2.6097574011f * m3 - 0.3413193965f * s3,
            -0.0041960863f * l3 - 0.7034186147f * m3 + 1.7076147010f * s3);
    }

    public readonly Color WithAlpha(float alpha) => this with { A = alpha };

    /// <summary>From <paramref name="from"/> to <paramref name="to"/>, <paramref name="amount"/> of the way, kept between
    /// the two.</summary>
    public static Color Mix(Color from, Color to, float amount)
    {
        var k = Math.Clamp(amount, 0, 1);
        return new(from.R + (to.R - from.R) * k, from.G + (to.G - from.G) * k, from.B + (to.B - from.B) * k, from.A + (to.A - from.A) * k);
    }

    public static implicit operator Color4(Color color) => new(color.R, color.G, color.B, color.A);

    /// <summary>As debug drawing's pens take a colour: a byte a channel.</summary>
    public static implicit operator DebugDraw.Color(Color color) => DebugDraw.Color.Rgba(color.R, color.G, color.B, color.A);

    /// <summary>The colour as amounts of light, which are what lights and materials reckon in, with its opacity last.</summary>
    public readonly Vector4 Linear => new(LinearRgb, A);

    public readonly Vector3 LinearRgb => new(Decode(R), Decode(G), Decode(B));

    /// <summary>How bright a linear colour is to the eye, by BT.709's weights.</summary>
    public static float Luminance(Vector3 linear) => Vector3.Dot(linear, LuminanceWeights);

    /// <summary>An amount of light, from nought to one, on the sRGB curve.</summary>
    public static float Encode(float linear)
    {
        var x = Math.Clamp(linear, 0, 1);
        return x <= LinearEnd ? LinearSlope * x : CurveScale * MathF.Pow(x, 1 / CurvePower) - CurveOffset;
    }

    /// <summary>The amount of light a number on the sRGB curve stands for.</summary>
    public static float Decode(float encoded) =>
        encoded <= LinearEnd * LinearSlope ? encoded / LinearSlope : MathF.Pow((encoded + CurveOffset) / CurveScale, CurvePower);
}
