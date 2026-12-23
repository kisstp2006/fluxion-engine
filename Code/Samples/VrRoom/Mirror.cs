// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.XR;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

namespace Fluxion.Samples.VrRoom;

/// <summary>A flat mirror facing its +z, <see cref="Size"/> metres across and up. A camera behind the glass, where the
/// player's head is mirrored, sees the room through it, and the glass shows the part of its picture that lies within the
/// frame.</summary>
[Component(Name = "Mirror", SnakeCaseFields = true)]
public struct Mirror
{
    public Vector2 Size;
    /// <summary>The camera behind the glass.</summary>
    public EntityId Camera;
    /// <summary>The part of the camera's picture the glass shows, and a pixel's size, once the picture drawn now is shown: a
    /// frame from now.</summary>
    internal Region Next;
    internal float NextPixelSize;
}

/// <summary>Moves each mirror's camera as the player's head moves.</summary>
[RunIn(Phase.Late)]
internal sealed class ReflectMirrors : GameSystem
{
    /// <summary>The glass is dark from nearer than this, in metres, and from flatter along it than this, as the tangent of
    /// half the angle its camera would have to see.</summary>
    private const float Nearest = 0.05f, Flattest = 8;
    /// <summary>A mirror farther to the side than this from where the head looks is seen by neither eye, in radians: more than
    /// headsets show, for how far a head turns while a frame is drawn.</summary>
    private const float WidestSight = 75 * MathF.PI / 180;

    protected override void Update()
    {
        var head = Entity.None;
        foreach (var chunk in World.Entities.Query<XrCamera3D, Camera3D>())
            if (chunk.Length > 0) head = World.EntityOf(chunk.Entities[0]);
        if (!head.IsAlive) return;
        var transforms = World.ModuleOrAdd<Transforms3D>();
        if (!transforms.TryWorldTransform(head.Id, out var eyes)) return;
        foreach (var chunk in World.Entities.Query<Mirror, Sprite3D>())
        {
            var mirrors = chunk.Column<Mirror>(0);
            var glasses = chunk.Column<Sprite3D>(1);
            for (var row = 0; row < mirrors.Length; row++)
                if (transforms.TryWorldTransform(chunk.Entities[row], out var placed)) Reflect(ref mirrors[row], ref glasses[row], placed, eyes);
        }
    }

    private void Reflect(ref Mirror mirror, ref Sprite3D glass, in Transform3D placed, in Transform3D eyes)
    {
        var camera = World.EntityOf(mirror.Camera);
        ref var view = ref camera.Get<RenderView3D>().Value;
        // The head in the mirror's own space, and how much of what it sees through the glass the camera has to.
        var head = Vector3.Transform(eyes.Position - placed.Position, Quaternion.Conjugate(placed.Rotation));
        var aspect = (float)view.Width / view.Height;
        var half = mirror.Size / 2;
        var reach = MathF.Max(half.Y + MathF.Abs(head.Y), (half.X + MathF.Abs(head.X)) / aspect);
        view.Enabled = head.Z > Nearest && reach < Flattest * head.Z && Sees(eyes, placed.Position, half.Length());
        if (!view.Enabled) return;

        ref var lens = ref camera.Get<Camera3D>().Value;
        (lens.FieldOfView, lens.Near) = (2 * MathF.Atan(reach / head.Z), head.Z);
        camera.Get<Transform3D>().Value = new Transform3D
        {
            Position = placed.Apply(head with { Z = -head.Z }), Rotation = placed.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI),
        };
        // The camera looks out of the glass, so its picture's left is the glass's right.
        float Across(float x) => 0.5f + (head.X - x) / (2 * reach * aspect);
        float Down(float y) => 0.5f - (y - head.Y) / (2 * reach);
        (glass.Region, glass.PixelSize) = (mirror.Next, mirror.NextPixelSize);
        glass.FlipX = true;
        mirror.Next = new Region(Across(half.X), Down(half.Y), Across(-half.X), Down(-half.Y));
        mirror.NextPixelSize = 2 * reach / view.Height;
    }

    /// <summary>Whether a ball of <paramref name="radius"/> round <paramref name="place"/> is within sight of the head.</summary>
    private static bool Sees(in Transform3D eyes, Vector3 place, float radius)
    {
        var way = place - eyes.Position;
        var distance = way.Length();
        if (distance <= radius) return true;
        var aside = MathF.Acos(Math.Clamp(Vector3.Dot(way / distance, Vector3.Transform(-Vector3.UnitZ, eyes.Rotation)), -1, 1));
        return aside - MathF.Asin(radius / distance) < WidestSight;
    }
}
