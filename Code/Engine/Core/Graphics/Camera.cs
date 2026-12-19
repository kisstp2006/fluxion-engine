// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Core.Graphics;

public enum CameraProjection : byte { Perspective, Orthographic }

/// <summary>Where a game looks from and how: what a game state keeps and the renderer reads. Right-handed, y up,
/// looking down negative z when not turned.</summary>
public sealed class Camera
{
    public const float DefaultFieldOfViewDegrees = 60f;
    public const float DefaultNearPlane = 0.1f;
    public const float DefaultFarPlane = 1000f;
    public const float DefaultOrthographicHeight = 10f;
    private const float DegreesToRadians = MathF.PI / 180f;

    public Vector3 Position { get; set; }
    public Quaternion Orientation { get; set; } = Quaternion.Identity;
    public CameraProjection Projection { get; set; } = CameraProjection.Perspective;
    /// <summary>Vertical, in degrees, for a perspective camera.</summary>
    public float FieldOfViewDegrees { get; set; } = DefaultFieldOfViewDegrees;
    /// <summary>How much of the world an orthographic camera shows from bottom to top.</summary>
    public float OrthographicHeight { get; set; } = DefaultOrthographicHeight;
    public float NearPlane { get; set; } = DefaultNearPlane;
    public float FarPlane { get; set; } = DefaultFarPlane;

    public Vector3 Forward => Vector3.Transform(-Vector3.UnitZ, Orientation);
    public Vector3 Up => Vector3.Transform(Vector3.UnitY, Orientation);
    public Vector3 Right => Vector3.Transform(Vector3.UnitX, Orientation);

    /// <summary>Turns the camera to look at <paramref name="target"/>, keeping <paramref name="up"/> up.</summary>
    public void LookAt(Vector3 target, Vector3 up)
    {
        var view = Matrix4x4.CreateLookAt(Position, target, up);
        Matrix4x4.Invert(view, out var world);
        Orientation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(world));
    }

    public Matrix4x4 ViewMatrix => Matrix4x4.CreateLookAt(Position, Position + Forward, Up);

    /// <summary>The projection for a view <paramref name="aspectRatio"/> wide for each unit high.</summary>
    public Matrix4x4 ProjectionMatrix(float aspectRatio) => Projection == CameraProjection.Perspective
        ? Matrix4x4.CreatePerspectiveFieldOfView(FieldOfViewDegrees * DegreesToRadians, aspectRatio, NearPlane, FarPlane)
        : Matrix4x4.CreateOrthographic(OrthographicHeight * aspectRatio, OrthographicHeight, NearPlane, FarPlane);
}
