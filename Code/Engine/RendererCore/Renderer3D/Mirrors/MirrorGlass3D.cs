// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Spatial;

namespace Fluxion.Renderer3D;

/// <summary>A <see cref="Mirror3D"/>'s glass where it stands in the world.</summary>
internal readonly struct MirrorGlass3D
{
    /// <summary>The part of the glass that is seen grows by one of so many steps from side to side: a head that moves a little leaves it as
    /// it is, and with it where each pixel of the picture is.</summary>
    private const float SeenSteps = 16;
    /// <summary>How much wider than it sees the viewer's camera is taken to be: past its edge the jitter moves its picture, and what is
    /// drawn is filtered.</summary>
    private const float SeenMargin = 1.02f;
    /// <summary>A quadrilateral's corners, and the most it can have once each of the four edges of what is seen and the eye's plane cut one off.</summary>
    private const int Corners = 4, CutCorners = Corners + 5;

    public required Vector3 Middle { get; init; }
    public required Quaternion Rotation { get; init; }
    /// <summary>Half of its width and height, in the world's metres.</summary>
    public required Vector2 Half { get; init; }

    public Vector3 Across => Vector3.Transform(Vector3.UnitX, Rotation) * Half.X;
    public Vector3 Up => Vector3.Transform(Vector3.UnitY, Rotation) * Half.Y;

    public static MirrorGlass3D Of(in Mirror3D mirror, in Transform3D placed) => new()
    {
        Middle = placed.Position, Rotation = placed.Rotation,
        Half = Vector2.Abs(new Vector2(mirror.Width * placed.Scale.X, mirror.Height * placed.Scale.Y)) / 2,
    };

    /// <summary>The part of the glass <paramref name="camera"/> sees: its left, bottom, right and top edge, from nought at the glass's own
    /// left and bottom edge to one at the others. False where none of its front is seen.</summary>
    public bool TrySee(in CameraView3D camera, out Vector4 seen)
    {
        seen = default;
        if (camera.Orthographic || Half.X <= 0 || Half.Y <= 0 || InFront(camera.Eye) <= Least.Near) return false;
        Span<Vector2> outline = stackalloc Vector2[CutCorners], cut = stackalloc Vector2[CutCorners];
        (outline[0], outline[1], outline[2], outline[3]) = (new(0, 0), new(1, 0), new(1, 1), new(0, 1));
        var count = Corners;
        // Each corner on the camera's picture, and from there how far within each of its edges, which is even across the glass.
        var corner = Vector4.Transform(new Vector4(Middle - Across - Up, 1), camera.PlainViewProjection);
        var across = Vector4.Transform(new Vector4(Across * 2, 0), camera.PlainViewProjection);
        var up = Vector4.Transform(new Vector4(Up * 2, 0), camera.PlainViewProjection);
        ReadOnlySpan<Vector4> edges =
            [new(0, 0, 0, 1), new(1, 0, 0, SeenMargin), new(-1, 0, 0, SeenMargin), new(0, 1, 0, SeenMargin), new(0, -1, 0, SeenMargin)];
        foreach (var edge in edges)
        {
            count = Cut(outline[..count], cut, new Vector3(Vector4.Dot(across, edge), Vector4.Dot(up, edge), Vector4.Dot(corner, edge)));
            if (count == 0) return false;
            cut[..count].CopyTo(outline);
        }
        var (least, most) = (Vector2.One, Vector2.Zero);
        foreach (var place in outline[..count]) (least, most) = (Vector2.Min(least, place), Vector2.Max(most, place));
        (least, most) = (least * SeenSteps, most * SeenSteps);
        seen = Vector4.Clamp(new Vector4(MathF.Floor(least.X), MathF.Floor(least.Y), MathF.Ceiling(most.X), MathF.Ceiling(most.Y)) / SeenSteps, Vector4.Zero, Vector4.One);
        return seen.X < seen.Z && seen.Y < seen.W;
    }

    /// <summary>What of <paramref name="outline"/> is where <paramref name="edge"/>'s x and y times a place, and its z, come to nought or
    /// more, in <paramref name="cut"/>; how many corners it has.</summary>
    private static int Cut(ReadOnlySpan<Vector2> outline, Span<Vector2> cut, Vector3 edge)
    {
        var count = 0;
        for (var at = 0; at < outline.Length; at++)
        {
            var (from, to) = (outline[at], outline[(at + 1) % outline.Length]);
            var (fromWithin, toWithin) = (Within(from), Within(to));
            if (fromWithin >= 0) cut[count++] = from;
            if (fromWithin >= 0 != toWithin >= 0) cut[count++] = Vector2.Lerp(from, to, fromWithin / (fromWithin - toWithin));
        }
        return count;

        float Within(Vector2 place) => Vector3.Dot(edge, new Vector3(place, 1));
    }

    /// <summary>How far in front of the glass <paramref name="place"/> is.</summary>
    private float InFront(Vector3 place) => Vector3.Dot(place - Middle, Vector3.Transform(Vector3.UnitZ, Rotation));

    /// <summary>How <paramref name="viewer"/>, who sees through <paramref name="lens"/> from <paramref name="eye"/>, sees the world in the
    /// part <paramref name="seen"/> of the glass: from behind it, where the eye is mirrored, straight out of it. What such a camera has at
    /// its left the glass shows at its right.</summary>
    public MirroredCamera3D CameraOf(in Mirror3D mirror, Vector3 eye, in Camera3D lens, Vector4 seen, Core.World.Entity viewer)
    {
        var head = Vector3.Transform(eye - Middle, Quaternion.Conjugate(Rotation));
        var behind = head with { Z = -head.Z };
        FieldOfView3D angles = new(Left: Angle(head.X - Along(seen.Z, Half.X)), Right: Angle(head.X - Along(seen.X, Half.X)),
            Up: Angle(Along(seen.W, Half.Y) - head.Y), Down: Angle(Along(seen.Y, Half.Y) - head.Y));
        var own = lens;
        (own.Near, own.Far, own.FieldOfView, own.CullMask) =
            (head.Z, mirror.Reach > 0 ? head.Z + mirror.Reach : lens.Far, angles.Up - angles.Down, mirror.Layers);
        var placed = new Transform3D { Position = Middle + Vector3.Transform(behind, Rotation), Rotation = Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) };
        return new MirroredCamera3D(own, placed, angles, viewer);

        float Angle(float aside) => MathF.Atan2(aside, head.Z);
        static float Along(float share, float half) => (share * 2 - 1) * half;
    }
}

/// <summary>What the glass's shaders draw it by (mirror-glass-block.fxs).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MirrorGlassBlock
{
    public static readonly int Size = Marshal.SizeOf<MirrorGlassBlock>();

    public Vector4 Middle, Across, Up, PreviousMiddle, PreviousAcross, PreviousUp;
    /// <summary>The part of the glass its picture shows: its left, bottom, right and top edge, from nought to one.</summary>
    public Vector4 Seen;
    public Vector4 Tint;
}
