// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The figures of a frame that darken the light from everywhere round them, as body-shade.fxs reads them: each as the capsules
/// <see cref="Bodies3D"/> told, and as one for all of them, which is enough from afar.</summary>
internal sealed class BodyShade3D : IDisposable
{
    public const string Shader = "body-shade";
    /// <summary>The most figures of a frame: the nearest. The shader knows the number too.</summary>
    public const int MostBodies = 64;
    private const int VectorsPerBody = 4, VectorsPerPart = 2;
    /// <summary>The pixels along a side of what one texel holds, and of what a group of threads does.</summary>
    public const uint PixelsPerTexel = 4, PixelsPerGroup = 16;
    private const int MostVectors = MostBodies * (VectorsPerBody + VectorsPerPart * Bodies3D.MostParts);
    /// <summary>How little of the light from everywhere a figure keeps where its shade ends.</summary>
    private const float FaintestShade = 0.04f;
    /// <summary>A figure whose shade is seen this many times smaller than it is far is not drawn with one.</summary>
    private const float FarthestReaches = 150;
    /// <summary>Its capsules are told apart to a bit farther than they stand out of the one for all: by this share of its size.</summary>
    private const float ToldApart = 0.15f;
    /// <summary>Turns of the power method: enough for a way that only has to look right.</summary>
    private const int AxisSteps = 8;

    private readonly Device _device;
    private readonly ShaderLibrary3D _shaders;
    private Pipeline _pipeline;
    private readonly NearestFew<int> _near = new(static places => $"Figures that darken the light round them are limited to {places} per frame. Only the nearest do.");
    private readonly Vector4[] _told = new Vector4[MostVectors];

    public BodyShade3D(Device device, ShaderLibrary3D shaders) => (_device, _shaders, Told) =
        (device, shaders, device.CreateBuffer(BufferKind.Storage, (nuint)(MostVectors * Unsafe.SizeOf<Vector4>()), false, "3D figures' bodies"));

    public GpuBuffer Told { get; }
    /// <summary>How many figures the frame has whose shade may be seen.</summary>
    public int Count { get; private set; }

    /// <summary>Takes the nearest of <paramref name="bodies"/> that the camera may see, none where there are none.</summary>
    public void Gather(Bodies3D? bodies, in CameraView3D camera)
    {
        Count = 0;
        if (bodies is not { Count: > 0 }) return;
        _near.Clear();
        for (var body = 0; body < bodies.Count; body++) _near.Add(body, Vector3.Distance(bodies.PartsOf(body)[0].From, camera.Eye));
        var next = MostBodies * VectorsPerBody;
        foreach (var body in _near.Take(MostBodies))
        {
            var parts = bodies.PartsOf(body);
            var whole = WholeOf(parts);
            var away = whole.Middle - camera.Eye;
            if (!camera.Orthographic && (Vector3.Dot(away, camera.Forward) < -whole.Reach || away.Length() > whole.Reach * FarthestReaches)) continue;
            var at = Count++ * VectorsPerBody;
            _told[at] = new(whole.Middle, whole.Reach);
            _told[at + 1] = new(next, parts.Length, whole.ToldApart, 0);
            (_told[at + 2], _told[at + 3]) = (new(whole.Capsule.From, whole.Capsule.Radius), new(whole.Capsule.To, 0));
            foreach (ref readonly var part in parts)
            {
                (_told[next], _told[next + 1]) = (new(part.From, part.Radius), new(part.To, 0));
                next += VectorsPerPart;
            }
        }
        if (Count == 0) return;
        _device.UpdateBuffer<Vector4>(Told, 0, _told.AsSpan(0, next));
        if (_pipeline.IsNone) _pipeline = _shaders.CreateCompute(Shader);
    }

    public void Use(CommandList list)
    {
        list.SetPipeline(_pipeline);
        list.SetStorageBuffer(0, Told);
    }

    /// <param name="ToldApart">From how near to the capsule's line the parts are told apart.</param>
    internal readonly record struct Whole(Vector3 Middle, float Reach, BodyPart3D Capsule, float ToldApart);

    /// <summary>The capsule that covers as much as all the parts do, along the way they lie, and how far they keep light from a surface.</summary>
    internal static Whole WholeOf(ReadOnlySpan<BodyPart3D> parts)
    {
        // What the parts cover of a far place's view: each at most its side and its two halves of a ball.
        var (low, high, middle, covered) = (new Vector3(float.MaxValue), new Vector3(float.MinValue), Vector3.Zero, 0f);
        foreach (ref readonly var part in parts)
        {
            var (thick, covers) = (new Vector3(part.Radius), CoveredBy(part));
            (low, high) = (Vector3.Min(low, Vector3.Min(part.From, part.To) - thick), Vector3.Max(high, Vector3.Max(part.From, part.To) + thick));
            (middle, covered) = (middle + (part.From + part.To) / 2 * covers, covered + covers);
        }
        middle /= MathF.Max(covered, float.Epsilon);
        var size = Vector3.Distance(low, high);
        var axis = AxisOf(parts, middle, high - low);
        var (first, last) = (float.MaxValue, float.MinValue);
        foreach (ref readonly var part in parts)
        {
            var (from, to) = (Vector3.Dot(part.From - middle, axis), Vector3.Dot(part.To - middle, axis));
            (first, last) = (MathF.Min(first, MathF.Min(from, to) - part.Radius), MathF.Max(last, MathF.Max(from, to) + part.Radius));
        }
        // As thick as it has to be to cover that much at that length: a ball where that is too short.
        const float corners = 4 - MathF.PI;
        var length = last - first;
        var under = length * length - corners * covered;
        var radius = under > 0 ? MathF.Min((length - MathF.Sqrt(under)) / corners, length / 2) : MathF.Sqrt(covered / MathF.PI);
        var half = MathF.Max(length / 2 - radius, 0);
        middle += axis * ((first + last) / 2);
        var capsule = new BodyPart3D(middle - axis * half, middle + axis * half, radius);
        var standsOut = radius;
        foreach (ref readonly var part in parts)
            standsOut = MathF.Max(standsOut, MathF.Max(Apart(part.From, capsule), Apart(part.To, capsule)) + part.Radius);
        return new((low + high) / 2, size / 2 + MathF.Sqrt(covered / (MathF.PI * FaintestShade)), capsule, standsOut + size * ToldApart);
    }

    private static float CoveredBy(in BodyPart3D part) => 2 * part.Radius * Vector3.Distance(part.From, part.To) + MathF.PI * part.Radius * part.Radius;

    /// <summary>The way in which the parts' ends lie farthest from their middle.</summary>
    private static Vector3 AxisOf(ReadOnlySpan<BodyPart3D> parts, Vector3 middle, Vector3 first)
    {
        var axis = Vector3.Normalize(first + new Vector3(float.Epsilon));
        for (var step = 0; step < AxisSteps; step++)
        {
            var next = Vector3.Zero;
            foreach (ref readonly var part in parts)
            {
                var (from, to, weight) = (part.From - middle, part.To - middle, CoveredBy(part));
                next += (from * Vector3.Dot(from, axis) + to * Vector3.Dot(to, axis)) * weight;
            }
            if (next.LengthSquared() <= float.Epsilon) break;
            axis = Vector3.Normalize(next);
        }
        return axis;
    }

    /// <summary>How far a place is from a capsule's line.</summary>
    private static float Apart(Vector3 place, in BodyPart3D capsule)
    {
        var along = capsule.To - capsule.From;
        var share = along.LengthSquared() > 0 ? Math.Clamp(Vector3.Dot(place - capsule.From, along) / along.LengthSquared(), 0, 1) : 0;
        return Vector3.Distance(place, capsule.From + along * share);
    }

    public void Dispose()
    {
        _device.Destroy(Told);
        if (!_pipeline.IsNone) _device.Destroy(_pipeline);
    }
}
