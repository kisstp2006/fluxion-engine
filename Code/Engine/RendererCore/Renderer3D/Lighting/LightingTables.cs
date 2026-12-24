// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Rhi;
using Noise = Fluxion.Smooth.Noise;

namespace Fluxion.Renderer3D;

/// <summary>The tables every lit pass reads, made once a renderer, in one texture: what a surface reflects of light
/// from everywhere by roughness and angle (brdf.fxs's split sum), right of it the area lights' transformed cosines,
/// under them blue noise for the shadows' dithering, and under that a band for each IES profile a light has used
/// (lights.fxs's profile_of); and the blue noise on its own for the passes after.</summary>
internal sealed class LightingTables : IDisposable
{
    /// <summary>Schlick's: how fast a surface's reflection grows toward a glance.</summary>
    private const float FresnelPower = 5;
    /// <summary>One over two to the thirty-second: turned bits as a share of one.</summary>
    private const float ShareOfBits = 1f / (1L << 32);
    public const int ReflectanceSide = 32;
    /// <summary>The lighting tables' texels across, the wider of the reflectance's and the area lights' side by side
    /// and the noise's; and down, the reflectance's, then the noise's.</summary>
    private const int LobesRight = ReflectanceSide + AreaLobes3D.Side;
    private const int TablesWidth = LobesRight > Noise.Size ? LobesRight : Noise.Size, FloatsPerTexel = 4;
    /// <summary>The first profile band's row, and how many bands there are room for.</summary>
    public const int ProfileTop = ReflectanceSide + Noise.Size, ProfileBands = 32;
    private const int TablesHeight = ProfileTop + ProfileBands * IesProfile.Rows;
    private const float NoiseSteps = byte.MaxValue;
    private const int GlossSamples = 1024;

    private static readonly Lazy<float[]> ReflectanceTexels = new(MakeReflectance);

    /// <summary>Works out beside the frames what the first of these takes a while over.</summary>
    internal static void MakeAhead() => _ = (ReflectanceTexels.Value, Noise.Blue.Length);

    private readonly Device _device;

    public LightingTables(Device device)
    {
        _device = device;
        var tables = new float[TablesWidth * TablesHeight * FloatsPerTexel];
        Put(tables, ReflectanceTexels.Value, 0, 0, ReflectanceSide);
        Put(tables, AreaLobes3D.Table, ReflectanceSide, 0, AreaLobes3D.Side);
        var blue = Noise.Blue;
        var noise = new float[blue.Length * FloatsPerTexel];
        for (var at = 0; at < blue.Length; at++) noise.AsSpan(at * FloatsPerTexel, FloatsPerTexel).Fill(blue[at] / NoiseSteps);
        Put(tables, noise, 0, ReflectanceSide, Noise.Size);
        Tables = device.CreateTexture(new TextureDesc
        {
            Width = TablesWidth, Height = TablesHeight, Format = Format.Rgba32Float, Usage = Usage.Sampled,
        }, MemoryMarshal.AsBytes(tables.AsSpan()), "3D lighting tables");
        var side = (uint)Noise.Size;
        var texels = new byte[blue.Length * 4];
        for (var at = 0; at < blue.Length; at++) texels[at * 4] = texels[at * 4 + 1] = texels[at * 4 + 2] = texels[at * 4 + 3] = blue[at];
        BlueNoise = device.CreateTexture(new TextureDesc { Width = side, Height = side, Format = Format.Rgba8Unorm, Usage = Usage.Sampled }, texels, "3D blue noise");
    }

    /// <summary>The reflectance (its side square, top left), the area lights' lobes (theirs, right of it) and the blue
    /// noise (under the reflectance).</summary>
    public Texture Tables { get; }
    public Texture BlueNoise { get; }

    /// <summary>Writes profile <paramref name="band"/>'s shares, a row round the light at a time, into its band's red.</summary>
    public void WriteProfile(int band, ReadOnlySpan<float> shares)
    {
        var texels = new float[IesProfile.Rows * TablesWidth * FloatsPerTexel];
        for (var row = 0; row < IesProfile.Rows; row++)
            for (var column = 0; column < IesProfile.Columns; column++) texels[(row * TablesWidth + column) * FloatsPerTexel] = shares[row * IesProfile.Columns + column];
        _device.WriteTexture(Tables, MemoryMarshal.AsBytes(texels.AsSpan()),
            new TextureRegion(0, 0, (uint)(ProfileTop + band * IesProfile.Rows), 0, TablesWidth, IesProfile.Rows, 1));
    }

    /// <summary>A square table of <paramref name="side"/> texels into the lighting tables, its corner at
    /// <paramref name="left"/>, <paramref name="top"/>.</summary>
    private static void Put(float[] tables, ReadOnlySpan<float> table, int left, int top, int side)
    {
        for (var row = 0; row < side; row++)
            table.Slice(row * side * FloatsPerTexel, side * FloatsPerTexel).CopyTo(tables.AsSpan(((top + row) * TablesWidth + left) * FloatsPerTexel));
    }

    /// <summary>For each roughness (down) and n.v (across), at the middles of the cells: the scale and bias of f0 in
    /// what GGX with height-correlated Smith reflects of light from everywhere (Karis 2013's split sum), by importance
    /// sampling.</summary>
    private static float[] MakeReflectance()
    {
        var texels = new float[ReflectanceSide * ReflectanceSide * 4];
        for (var row = 0; row < ReflectanceSide; row++)
        {
            var roughness = (row + 0.5f) / ReflectanceSide;
            var alpha = roughness * roughness;
            for (var column = 0; column < ReflectanceSide; column++)
            {
                var cosine = MathF.Max((column + 0.5f) / ReflectanceSide, Least.Near);
                var view = new Vector3(MathF.Sqrt(1 - cosine * cosine), 0, cosine);
                double scale = 0, bias = 0;
                for (var sample = 0; sample < GlossSamples; sample++)
                {
                    var (first, second) = Hammersley(sample, GlossSamples);
                    // A half vector GGX would choose, and the light it reflects the view into.
                    var cosineHalf = MathF.Sqrt((1 - second) / (1 + (alpha * alpha - 1) * second));
                    var sineHalf = MathF.Sqrt(1 - cosineHalf * cosineHalf);
                    var turn = 2 * MathF.PI * first;
                    var half = new Vector3(sineHalf * MathF.Cos(turn), sineHalf * MathF.Sin(turn), cosineHalf);
                    var viewHalf = Vector3.Dot(view, half);
                    var light = 2 * viewHalf * half - view;
                    if (light.Z <= 0 || viewHalf <= 0) continue;
                    var visible = SmithVisibility(cosine, light.Z, alpha) * 4 * light.Z * viewHalf / cosineHalf;
                    var glance = MathF.Pow(1 - viewHalf, FresnelPower);
                    scale += (1 - glance) * visible;
                    bias += glance * visible;
                }
                var at = (row * ReflectanceSide + column) * 4;
                texels[at] = (float)(scale / GlossSamples);
                texels[at + 1] = (float)(bias / GlossSamples);
                texels[at + 3] = 1;
            }
        }
        return texels;
    }

    private static (float First, float Second) Hammersley(int index, int count)
    {
        var bits = (uint)index;
        bits = (bits << 16) | (bits >> 16);
        bits = ((bits & 0x55555555u) << 1) | ((bits & 0xAAAAAAAAu) >> 1);
        bits = ((bits & 0x33333333u) << 2) | ((bits & 0xCCCCCCCCu) >> 2);
        bits = ((bits & 0x0F0F0F0Fu) << 4) | ((bits & 0xF0F0F0F0u) >> 4);
        bits = ((bits & 0x00FF00FFu) << 8) | ((bits & 0xFF00FF00u) >> 8);
        return ((index + 0.5f) / count, bits * ShareOfBits);
    }

    private static float SmithVisibility(float viewCosine, float lightCosine, float alpha)
    {
        var alphaSquared = alpha * alpha;
        var towardView = lightCosine * MathF.Sqrt((viewCosine - alphaSquared * viewCosine) * viewCosine + alphaSquared);
        var towardLight = viewCosine * MathF.Sqrt((lightCosine - alphaSquared * lightCosine) * lightCosine + alphaSquared);
        return 0.5f / MathF.Max(towardView + towardLight, Least.Length);
    }

    public void Dispose()
    {
        _device.Destroy(Tables);
        _device.Destroy(BlueNoise);
    }
}
