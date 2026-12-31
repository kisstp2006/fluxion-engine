// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;

namespace Fluxion.Renderer3D;

/// <summary>A camera as one frame sees through it: its matrices for row vectors, depth reversed (one at the near plane,
/// nought at the far one), the jittered one that draws and the plain one that culls and measures motion, its frustum
/// in the world, and where it is and looks.</summary>
public readonly struct CameraView3D
{
    /// <summary>The frames of the jitter's cycle at the picture's size, and the most when upscaling.</summary>
    private const int JitterLength = 8, MostJitterLength = 128;

    /// <summary>How many times as far as the near plane a camera's far one is at least; and a mirrored viewer's, whose near plane is the
    /// glass, so far off that what is seen past it may end sooner.</summary>
    public const float LeastFar = 2, LeastFarMirrored = 1.001f;

    /// <summary>Two depths a ray is drawn through: the near plane's, and one behind it.</summary>
    private const float NearDepth = 1, FartherDepth = 0.5f;

    /// <summary>Turns depth around: z becomes w - z.</summary>
    private static readonly Matrix4x4 Reversed = new(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, -1, 0, 0, 0, 1, 1);

    public Matrix4x4 View { get; init; }
    public Matrix4x4 Projection { get; init; }
    /// <summary>What draws: moved by the frame's jitter.</summary>
    public Matrix4x4 ViewProjection { get; init; }
    /// <summary>What culls and measures motion.</summary>
    public Matrix4x4 PlainViewProjection { get; init; }
    public Vector3 Eye { get; init; }
    public Vector3 Forward { get; init; }
    public bool Orthographic { get; init; }
    public Vector2 Jitter { get; init; }
    /// <summary>The planes projected with: the lens's, kept apart and in front.</summary>
    public float Near { get; init; }
    public float Far { get; init; }

    /// <summary>The frames of the jitter's cycle for a world drawn <paramref name="drawn"/> pixels across and upscaled to
    /// <paramref name="picture"/>: eight times the square of the upscale, as FSR has it, so that the samples fall on as
    /// many places in each of the picture's pixels as at its own size.</summary>
    public static int JitterCycle(uint picture, uint drawn)
    {
        var upscale = (float)picture / Math.Max(drawn, 1);
        return Math.Clamp((int)MathF.Ceiling(JitterLength * upscale * upscale), JitterLength, MostJitterLength);
    }

    /// <summary><paramref name="lens"/> placed at <paramref name="placed"/>, on a picture <paramref name="width"/> by
    /// <paramref name="height"/> pixels, jittered for frame <paramref name="frame"/> when it asks, through a cycle of
    /// <paramref name="jitterLength"/> frames. A perspective lens seen through <paramref name="offAxis"/>, as a headset's
    /// eye is, takes its angles in place of the field of view and the picture's aspect. The far plane is at least
    /// <paramref name="leastFar"/> times as far as the near one. A lens without jitter is moved by <paramref name="shift"/>, a part of a pixel.</summary>
    public static CameraView3D From(in Camera3D lens, in Transform3D placed, float width, float height, long frame,
                                    int jitterLength = JitterLength, FieldOfView3D? offAxis = null, float leastFar = LeastFar, Vector2 shift = default)
    {
        var aspect = width / MathF.Max(height, 1);
        var near = MathF.Max(lens.Near, Least.Near);
        var far = MathF.Max(lens.Far, near * leastFar);
        var projection = lens.Projection == Projection3D.Orthographic
            ? Matrix4x4.CreateOrthographic(lens.Size * aspect, lens.Size, near, far)
            : offAxis is { } eye
                ? Matrix4x4.CreatePerspectiveOffCenter(near * MathF.Tan(eye.Left), near * MathF.Tan(eye.Right), near * MathF.Tan(eye.Down), near * MathF.Tan(eye.Up), near, far)
                : Matrix4x4.CreatePerspectiveFieldOfView(Math.Clamp(lens.FieldOfView, Least.Size, MathF.PI - Least.Size), aspect, near, far);
        projection *= Reversed;
        var world = Matrix4x4.CreateFromQuaternion(placed.Rotation) * Matrix4x4.CreateTranslation(placed.Position);
        Matrix4x4.Invert(world, out var view);
        var plain = view * projection;
        var jitter = lens.Jitter ? WithinPixel((int)(frame % Math.Max(jitterLength, 1))) : shift;
        // A part of a pixel in clip space, times w: the same part wherever the point is.
        var moved = new Vector2(jitter.X * 2 / MathF.Max(width, 1), -jitter.Y * 2 / MathF.Max(height, 1));
        return new CameraView3D
        {
            View = view, Projection = projection, PlainViewProjection = plain,
            ViewProjection = jitter != Vector2.Zero ? Jittered(plain, moved) : plain,
            Eye = placed.Position, Forward = Vector3.Transform(-Vector3.UnitZ, placed.Rotation),
            Orthographic = lens.Projection == Projection3D.Orthographic, Jitter = jitter, Near = near, Far = far,
        };
    }

    /// <summary>Places that go evenly through a pixel, however many of them are taken: from -0.5 to 0.5 about its middle.</summary>
    /// <param name="number">From nought on.</param>
    public static Vector2 WithinPixel(int number) => new(Halton(number + 1, 2) - 0.5f, Halton(number + 1, 3) - 0.5f);

    /// <summary>Clip space's x and y moved by <paramref name="shift"/> times w: the w column added into the x and y ones.</summary>
    private static Matrix4x4 Jittered(in Matrix4x4 plain, Vector2 shift)
    {
        var result = plain;
        result.M11 += plain.M14 * shift.X;
        result.M21 += plain.M24 * shift.X;
        result.M31 += plain.M34 * shift.X;
        result.M41 += plain.M44 * shift.X;
        result.M12 += plain.M14 * shift.Y;
        result.M22 += plain.M24 * shift.Y;
        result.M32 += plain.M34 * shift.Y;
        result.M42 += plain.M44 * shift.Y;
        return result;
    }

    /// <summary>The ray into the world through <paramref name="pointer"/>, in pixels from the top left of a picture of
    /// <paramref name="size"/>: from the near plane, along a way of length one. None for a picture of no size.</summary>
    public (Vector3 From, Vector3 Along)? RayThrough(Vector2 pointer, Vector2 size)
    {
        if (size.X <= 0 || size.Y <= 0 || !Matrix4x4.Invert(PlainViewProjection, out var unseen)) return null;
        var across = new Vector2(pointer.X / size.X * 2 - 1, 1 - pointer.Y / size.Y * 2);
        var from = Unproject(across, NearDepth, unseen);
        return (from, Vector3.Normalize(Unproject(across, FartherDepth, unseen) - from));
    }

    private static Vector3 Unproject(Vector2 across, float depth, in Matrix4x4 unseen)
    {
        var point = Vector4.Transform(new Vector4(across, depth, 1), unseen);
        return new Vector3(point.X, point.Y, point.Z) / point.W;
    }

    /// <summary>The <paramref name="index"/>th number of the Halton sequence in <paramref name="radix"/>, in [0, 1).</summary>
    public static float Halton(int index, int radix)
    {
        var result = 0f;
        var fraction = 1f / radix;
        while (index > 0)
        {
            result += index % radix * fraction;
            index /= radix;
            fraction /= radix;
        }
        return result;
    }

    public const int FrustumPlanes = 6;

    /// <summary>The six planes of the frustum <paramref name="viewProjection"/> sees, in the world, each normalised: a
    /// point is inside where dot(plane.xyz, point) + plane.w is not below nought.</summary>
    public static void Planes(in Matrix4x4 viewProjection, Span<Vector4> planes)
    {
        var x = new Vector4(viewProjection.M11, viewProjection.M21, viewProjection.M31, viewProjection.M41);
        var y = new Vector4(viewProjection.M12, viewProjection.M22, viewProjection.M32, viewProjection.M42);
        var z = new Vector4(viewProjection.M13, viewProjection.M23, viewProjection.M33, viewProjection.M43);
        var w = new Vector4(viewProjection.M14, viewProjection.M24, viewProjection.M34, viewProjection.M44);
        planes[0] = w + x;
        planes[1] = w - x;
        planes[2] = w + y;
        planes[3] = w - y;
        // Depth is reversed: the near plane is where z reaches w, the far one where it reaches nought.
        planes[4] = w - z;
        planes[5] = z;
        for (var at = 0; at < FrustumPlanes; at++)
        {
            var length = new Vector3(planes[at].X, planes[at].Y, planes[at].Z).Length();
            if (length > 0) planes[at] /= length;
        }
    }
}
