// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.DebugDraw;
using Fluxion.Ecs;
using Fluxion.Plugins.DebugDraw;

namespace Fluxion.Plugins.Physics3D;

/// <summary>The 3D physics' debug views: every collider's shape in its body's colour - green static, blue kinematic,
/// orange moving, cyan an area's - a convex or mesh one as its triangles' edges; each moving body's place, with an arrow
/// as long as a tenth of a second of its travel; and its numbers on the stats view's line. Drawn where the transforms
/// are between fixed steps, so a shape stays on what it shapes. Nothing without the DebugDraw plugin.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
public sealed class DrawPhysicsViews3D : GameSystem
{
    /// <summary>How long a body's cross is, in metres.</summary>
    private const float Reach = 0.2f;
    /// <summary>A second of travel, drawn this long.</summary>
    private const float ArrowSeconds = 0.1f;
    /// <summary>The least travel an arrow is drawn for, in metres.</summary>
    private const float LeastArrow = 0.01f;

    private PhysicsWorld3D _physics = null!;
    private Transforms3D _transforms = null!;
    private CollisionMeshes3D _meshes = null!;
    private DebugDrawing? _debug;

    protected override void OnAdded()
    {
        _physics = World.ModuleOrAdd<PhysicsWorld3D>();
        _transforms = World.ModuleOrAdd<Transforms3D>();
        _meshes = World.ModuleOrAdd<CollisionMeshes3D>();
    }

    private void WriteStats(ref TextBuilder line)
    {
        line.AppendLiteral("  ");
        line.AppendFormatted(_physics.BodyCount);
        line.AppendLiteral(" bodies 3D, ");
        line.AppendFormatted(_physics.AwakeCount);
        line.AppendLiteral(" awake");
    }

    protected override void Update()
    {
        if (_debug is null)
        {
            // Made with the world by the DebugDraw plugin, when it is on: looked for until it is there.
            if (!World.TryGetModule<DebugDrawing>(out var found)) return;
            found.StatsWriters.Add(WriteStats);
            _debug = found;
        }
        if (!_debug.Visible) return;
        ref readonly var views = ref _debug.Views;
        var pen = _debug.World3D;
        if (views.Colliders) DrawColliders(pen);
        if (views.Bodies) DrawBodies(pen);
    }

    private void DrawColliders(Pen pen)
    {
        var alpha = Time.Alpha;
        foreach (var chunk in World.Entities.Query<Transform3D, Collider3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var colliders = chunk.Column<Collider3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < colliders.Length; row++)
            {
                if (!_transforms.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                DrawShape(pen, entities[row], colliders[row], placed, ColourOf(entities[row]));
            }
        }
    }

    /// <summary>The colour of the body a collider shapes: on its entity, or the nearest above it; static where none is.</summary>
    private Color ColourOf(EntityId entity)
    {
        var tree = World.Tree;
        for (var at = entity; !at.IsNone; at = tree.ParentOf(at))
        {
            ref var body = ref World.Entities.Find<RigidBody3D>(at);
            if (!Unsafe.IsNullRef(ref body))
                return body.Kind switch { BodyKind3D.Static => Color.Green, BodyKind3D.Kinematic => Color.Blue, _ => Color.Orange };
            if (World.Entities.Has<Area3D>(at)) return Color.Cyan;
        }
        return Color.Green;
    }

    private void DrawShape(Pen pen, EntityId entity, in Collider3D collider, in Transform3D placed, Color colour)
    {
        var scale = placed.Scale;
        var turn = placed.Rotation * collider.Rotation;
        var centre = Vector3.Transform(collider.Offset, placed.Matrix);
        var across = MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Z));
        var up = Vector3.Transform(Vector3.UnitY, turn);
        switch (collider.Shape)
        {
            case ColliderShape3D.Box:
                pen.OrientedBox(centre, collider.Extents * Vector3.Abs(scale), turn, colour);
                break;
            case ColliderShape3D.Sphere:
                pen.Sphere(centre, collider.Radius * MathF.Max(across, MathF.Abs(scale.Y)), colour);
                break;
            case ColliderShape3D.Capsule:
            {
                var radius = collider.Radius * across;
                var half = MathF.Max(collider.Height * MathF.Abs(scale.Y) / 2 - radius, 0);
                pen.Capsule(centre - up * half, centre + up * half, radius, colour);
                break;
            }
            case ColliderShape3D.Cylinder:
            {
                var half = collider.Height * MathF.Abs(scale.Y) / 2;
                pen.Cylinder(centre - up * half, centre + up * half, collider.Radius * across, colour);
                break;
            }
            default:
                if (!_meshes.TryGet(entity, collider, out var mesh))
                {
                    pen.Cross(centre, Reach, colour);
                    break;
                }
                var matrix = Matrix4x4.CreateFromQuaternion(collider.Rotation) * Matrix4x4.CreateTranslation(collider.Offset) * placed.Matrix;
                var indices = mesh.Indices;
                for (var at = 0; at + 2 < indices.Length; at += 3)
                {
                    var first = Vector3.Transform(mesh.Vertices[indices[at]], matrix);
                    var second = Vector3.Transform(mesh.Vertices[indices[at + 1]], matrix);
                    var third = Vector3.Transform(mesh.Vertices[indices[at + 2]], matrix);
                    pen.Line(first, second, colour);
                    pen.Line(second, third, colour);
                    pen.Line(third, first, colour);
                }
                break;
        }
    }

    private void DrawBodies(Pen pen)
    {
        var alpha = Time.Alpha;
        foreach (var chunk in World.Entities.Query<Transform3D, RigidBody3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var bodies = chunk.Column<RigidBody3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < bodies.Length; row++)
            {
                ref readonly var body = ref bodies[row];
                if (body.Kind == BodyKind3D.Static || !_transforms.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                pen.Cross(placed.Position, Reach, Color.Yellow);
                var travel = body.LinearVelocity * ArrowSeconds;
                if (travel.LengthSquared() > LeastArrow * LeastArrow) pen.Arrow(placed.Position, placed.Position + travel, Color.Yellow);
            }
        }
    }
}
