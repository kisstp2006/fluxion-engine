// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Import;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What there is to know of a picture that is a <see cref="SkyPicture3D"/>.</summary>
public static class SkyPictures
{
    /// <summary>A sun is looked for in the first level at most so wide: there it is still a texel and a half across.</summary>
    private const int WidthLookedAt = 1024;
    /// <summary>What belongs to a sun is within so many radians of its brightest place: its disc and the glow a lens makes round it.</summary>
    private const float SunReach = 0.1f;
    /// <summary>The least illuminance that is worth a light of its own, for a picture whose one is a nit.</summary>
    private const float LeastSun = 0.05f;
    private const int Channels = 4;

    /// <summary>The sun of <paramref name="picture"/> as <paramref name="sky"/> shows it, as the light it is left out for: which way it shines, and
    /// how brightly, with all that the picture has past <see cref="SkyPicture3D.BrightestLight"/> round its brightest place. Null where nothing in it is
    /// as bright, as under clouds or in a room with large windows.</summary>
    public static (Quaternion Rotation, DirectionalLight3D Light)? SunOf(Picture picture, in SkyPicture3D sky)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (sky.BrightestLight <= 0 || Texels(picture, out var width, out var height) is not { } texels) return null;
        Vector3 LightAt(int at) => new(texels[at * Channels], texels[at * Channels + 1], texels[at * Channels + 2]);

        var brightest = 0;
        for (var at = 1; at < width * height; at++)
            if (Strongest(LightAt(at)) > Strongest(LightAt(brightest))) brightest = at;
        var middle = Way(brightest);

        var (sum, toward) = (Vector3.Zero, Vector3.Zero);
        for (var at = 0; at < width * height; at++)
        {
            var light = LightAt(at);
            var strength = Strongest(light);
            if (strength <= sky.BrightestLight || Vector3.Dot(Way(at), middle) < MathF.Cos(SunReach)) continue;
            var row = at / width;
            var solidAngle = 2 * MathF.PI / width * (MathF.PI / height) * MathF.Sin(MathF.PI * (row + 0.5f) / height);
            var past = light * (solidAngle * (1 - sky.BrightestLight / strength));
            sum += past;
            toward += Way(at) * Strongest(past);
        }
        if (Strongest(sum) < LeastSun) return null;

        var illuminance = sum * sky.Tint.LinearRgb * MathF.Max(sky.Luminance, 0);
        var most = MathF.Max(Strongest(illuminance), float.Epsilon);
        var colour = illuminance / most;
        return (Facing(-Vector3.Normalize(TurnedBy(toward, sky.Turn))), new DirectionalLight3D { Illuminance = most, Color = Color.FromLinear(colour.X, colour.Y, colour.Z, 1) });

        // Where a texel is seen from the picture's middle, the picture not turned.
        Vector3 Way(int at)
        {
            var (round, down) = (2 * MathF.PI * ((at % width + 0.5f) / width - 0.5f), MathF.PI * (at / width + 0.5f) / height);
            return new Vector3(MathF.Sin(down) * MathF.Sin(round), MathF.Cos(down), -MathF.Sin(down) * MathF.Cos(round));
        }
    }

    /// <summary>How much light of the sky falls on a thing, in lux: that of all sides on average, its sun held to what <paramref name="sky"/> lights with. Nought of a
    /// picture that holds no light past white.</summary>
    public static float IlluminanceOf(Picture picture, in SkyPicture3D sky)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (Texels(picture, out var width, out var height) is not { } texels) return 0;
        var most = sky.BrightestLight > 0 ? sky.BrightestLight : float.MaxValue;
        var (sum, all) = (Vector3.Zero, 0f);
        for (var row = 0; row < height; row++)
        {
            // A row near straight up or down spans less of what is round.
            var share = MathF.Sin(MathF.PI * (row + 0.5f) / height);
            for (var at = row * width; at < (row + 1) * width; at++)
            {
                var light = new Vector3(texels[at * Channels], texels[at * Channels + 1], texels[at * Channels + 2]);
                sum += light * (share * MathF.Min(1, most / MathF.Max(Strongest(light), float.Epsilon)));
            }
            all += share * width;
        }
        return MathF.PI * Vector3.Dot(sum / all * sky.Tint.LinearRgb, Luminances) * MathF.Max(sky.Luminance, 0);
    }

    /// <summary>How bright each primary looks.</summary>
    private static readonly Vector3 Luminances = new(0.2126f, 0.7152f, 0.0722f);

    private static float Strongest(Vector3 light) => MathF.Max(light.X, MathF.Max(light.Y, light.Z));

    private static Vector3 TurnedBy(Vector3 way, float turn) => Vector3.Transform(way, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn));

    /// <summary>The rotation of what looks along <paramref name="forward"/>.</summary>
    private static Quaternion Facing(Vector3 forward)
    {
        const float NearlyUp = 0.999f;
        return Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, forward, MathF.Abs(forward.Y) > NearlyUp ? Vector3.UnitZ : Vector3.UnitY));
    }

    /// <summary>The light of a level of the picture, linear, four floats a texel; null of one that holds none past white.</summary>
    private static float[]? Texels(Picture picture, out int width, out int height)
    {
        var level = 0;
        while (level + 1 < picture.Kept.Count && picture.Width >> level > WidthLookedAt) level++;
        (width, height) = (Math.Max(picture.Width >> level, 1), Math.Max(picture.Height >> level, 1));
        switch (picture.Format)
        {
            case Format.Bc6hRgbUfloat:
                var texels = new float[width * height * Channels];
                ImportedModel.Decompress<float>(TextureFormat.Bc6h, picture.Kept[level], width, height, texels);
                return texels;
            case Format.Rgba16Float:
                return Array.ConvertAll(MemoryMarshal.Cast<byte, Half>(picture.Kept[level]).ToArray(), static light => (float)light);
            default:
                return null;
        }
    }
}
