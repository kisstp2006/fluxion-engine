// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.World;
using Fluxion.DebugDraw;
using Fluxion.Physics;
using Fluxion.Plugins.DebugDraw;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.Physics2D;

/// <summary>The physics' debug views - every collider in its body's colour, where the moving bodies are heading - and
/// its numbers on the stats view's line. Drawn where the sprites are, between fixed steps, so an outline stays on its
/// sprite. Nothing without the DebugDraw plugin.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
public sealed class DrawPhysicsViews2D : GameSystem
{
    /// <summary>How long a centre's cross is, in world units.</summary>
    private const float Reach = 16;
    /// <summary>A second of travel, drawn this long.</summary>
    private const float ArrowSeconds = 0.1f;

    private PhysicsWorld2D _physics = null!;
    private Transforms2D _transforms = null!;
    private DebugDrawing? _debug;

    protected override void OnAdded()
    {
        _physics = World.ModuleOrAdd<PhysicsWorld2D>();
        _transforms = World.ModuleOrAdd<Transforms2D>();
    }

    private void WriteStats(ref TextBuilder line)
    {
        line.AppendLiteral("  ");
        line.AppendFormatted(_physics.BodyCount);
        line.AppendLiteral(" bodies, ");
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
        var debug = _debug;
        if (!debug.Visible) return;
        ref readonly var views = ref debug.Views;
        if (!views.Colliders && !views.Bodies) return;
        var pen = debug.World2D;
        var alpha = Time.Alpha;
        if (views.Colliders)
        {
            for (var index = 0; index < _physics.Room; index++)
                if (_physics.TryShapeAt(index, out var shape, out var body)) DrawShape(pen, shape, body, alpha);
            foreach (var body in _physics.TileBodies)
                for (var shape = _physics.Physics.Get(body).FirstShape; !shape.IsNone; shape = _physics.Physics.NextShapeOnBody(shape))
                    DrawShape(pen, shape, body, alpha);
        }
        if (views.Bodies)
        {
            for (var index = 0; index < _physics.Room; index++)
            {
                if (!_physics.TryBodyAt(index, out var entity, out var body)) continue;
                ref var held = ref _physics.Physics.Get(body);
                if (Unsafe.IsNullRef(ref held) || held.Type == (byte)BodyType.Static) continue;
                var pose = PoseOf(entity, held, alpha);
                var centre = pose.Apply(held.LocalCenter);
                var colour = held.Awake ? Color.Yellow : Color.Gray;
                pen.Cross2D(centre, Reach / 2, colour);
                var travel = held.LinearVelocity * ArrowSeconds;
                if (travel.LengthSquared() > 1) pen.Arrow2D(centre, centre + travel, colour);
            }
        }
    }

    private void DrawShape(Pen pen, Shape shape, Body body, float alpha)
    {
        ref var held = ref _physics.Physics.Get(body);
        if (Unsafe.IsNullRef(ref held)) return;
        ref var made = ref _physics.Physics.Get(shape);
        if (Unsafe.IsNullRef(ref made)) return;
        var pose = PoseOf(new Ecs.EntityId(held.UserData), held, alpha);
        var colour = made.Sensor ? Color.Cyan : (BodyType)held.Type switch
        {
            BodyType.Static => Color.Green,
            BodyType.Kinematic => Color.Blue,
            _ => held.Awake ? Color.Orange : Color.Gray,
        };
        ref readonly var geometry = ref made.Geometry;
        switch (geometry.Type)
        {
            case GeometryType.Polygon:
            {
                Span<Vector2> corners = stackalloc Vector2[8];
                var count = (int)geometry.Polygon.Count;
                for (var at = 0; at < count; at++) corners[at] = pose.Apply(geometry.Polygon.Vertices[at]);
                pen.Polygon2D(corners[..count], colour);
                break;
            }
            case GeometryType.Circle:
            {
                var centre = pose.Apply(geometry.Circle.Center);
                pen.Circle2D(centre, geometry.Circle.Radius, colour);
                // A spoke, so a rolling ball is seen to roll.
                pen.Line2D(centre, centre + pose.Turn(new Vector2(geometry.Circle.Radius, 0)), colour);
                break;
            }
            default:
            {
                var a = pose.Apply(geometry.Capsule.Center1);
                var b = pose.Apply(geometry.Capsule.Center2);
                var radius = geometry.Capsule.Radius;
                pen.Circle2D(a, radius, colour);
                pen.Circle2D(b, radius, colour);
                var along = b - a;
                var length = along.Length();
                if (length > 0)
                {
                    var side = new Vector2(-along.Y, along.X) * (radius / length);
                    pen.Line2D(a + side, b + side, colour);
                    pen.Line2D(a - side, b - side, colour);
                }
                break;
            }
        }
    }

    /// <summary>Where a body is drawn: its entity's transform between fixed steps, as its sprite is; the step's own
    /// pose for a body a game made itself.</summary>
    private Pose PoseOf(Ecs.EntityId owner, in BodyData body, float alpha)
    {
        if (!owner.IsNone)
        {
            ref var local = ref World.Entities.Find<Transform2D>(owner);
            if (!Unsafe.IsNullRef(ref local) && _transforms.TryResolve(owner, local, alpha, out var placed)) return new Pose(placed.X, placed.Y, placed.Rotation);
        }
        return new Pose(body.Transform.P.X, body.Transform.P.Y, body.Angle);
    }

    private readonly struct Pose(float x, float y, float radians)
    {
        private readonly float _cos = MathF.Cos(radians), _sin = MathF.Sin(radians);

        public Vector2 Turn(Vector2 point) => new(point.X * _cos - point.Y * _sin, point.X * _sin + point.Y * _cos);

        public Vector2 Apply(Vector2 point) => Turn(point) + new Vector2(x, y);
    }
}
