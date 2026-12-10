// SPDX-License-Identifier: BSD-3-Clause
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The tables every lit pass reads, made once a renderer: what a surface reflects of light from everywhere
/// by roughness and angle (brdf.fxs's split sum), the area lights' transformed cosines, and blue noise for
/// dithering.</summary>
internal sealed class LightingTables : IDisposable
{
    public const int ReflectanceSide = 32;
    private const int GlossSamples = 1024;

    private static readonly Lazy<float[]> ReflectanceTexels = new(MakeReflectance);

    private readonly Device _device;

    public LightingTables(Device device)
    {
        _device = device;
        Reflectance = device.CreateTexture(new TextureDesc
        {
            Width = ReflectanceSide, Height = ReflectanceSide, Format = Format.Rgba32Float, Usage = Usage.Sampled,
        }, MemoryMarshal.AsBytes(ReflectanceTexels.Value.AsSpan()), "3D reflectance");
        AreaLobes = device.CreateTexture(new TextureDesc
        {
            Width = AreaLobes3D.Side, Height = AreaLobes3D.Side, Format = Format.Rgba32Float, Usage = Usage.Sampled,
        }, MemoryMarshal.AsBytes(AreaLobes3D.Table), "3D area light lobes");
        var blue = Fluxion.Smooth.Noise.Blue;
        var side = (uint)Fluxion.Smooth.Noise.Size;
        var texels = new byte[blue.Length * 4];
        for (var at = 0; at < blue.Length; at++) texels[at * 4] = texels[at * 4 + 1] = texels[at * 4 + 2] = texels[at * 4 + 3] = blue[at];
        BlueNoise = device.CreateTexture(new TextureDesc { Width = side, Height = side, Format = Format.Rgba8Unorm, Usage = Usage.Sampled }, texels, "3D blue noise");
    }

    public Texture Reflectance { get; }
    public Texture AreaLobes { get; }
    public Texture BlueNoise { get; }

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
                var cosine = MathF.Max((column + 0.5f) / ReflectanceSide, 1e-4f);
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
                    var glance = MathF.Pow(1 - viewHalf, 5);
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
        return ((index + 0.5f) / count, bits * 2.3283064365386963e-10f);
    }

    private static float SmithVisibility(float viewCosine, float lightCosine, float alpha)
    {
        var alphaSquared = alpha * alpha;
        var towardView = lightCosine * MathF.Sqrt((viewCosine - alphaSquared * viewCosine) * viewCosine + alphaSquared);
        var towardLight = viewCosine * MathF.Sqrt((lightCosine - alphaSquared * lightCosine) * lightCosine + alphaSquared);
        return 0.5f / MathF.Max(towardView + towardLight, 1e-7f);
    }

    public void Dispose()
    {
        _device.Destroy(Reflectance);
        _device.Destroy(AreaLobes);
        _device.Destroy(BlueNoise);
    }
}
