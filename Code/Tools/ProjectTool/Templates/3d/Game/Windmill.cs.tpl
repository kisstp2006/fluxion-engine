namespace {{Namespace}};

using System;
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

internal static class Windmill
{
    public static Entity Build(GameWorld world, Graphics3D graphics)
    {
        // Every piece shares one cube mesh. Each entity picks its own size and material.
        var cube = MeshInstance3D.Of(graphics.AddMesh("cube", Mesh3D.Box(Vector3.One)));
        Material3D Paint(string name, float r, float g, float b) =>
            Material3D.Of(graphics.AddMaterial(name, new Material { Color = new(r, g, b, 1), Roughness = 0.85f }));
        Entity Box(Material3D paint, Vector3 position, Vector3 size, float roll = 0) =>
            world.Spawn(new Transform3D { Position = position, Scale = size,
                Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll) }, cube, paint);

        var oak = Paint("oak", 0.15f, 0.052f, 0.035f);
        var grass = Paint("grass", 0.38f, 0.72f, 0.16f);
        var pine = Paint("pine", 0.028f, 0.33f, 0.19f);
        var brick = Paint("brick", 0.84f, 0.088f, 0.035f);
        var cream = Paint("cream", 1, 0.86f, 0.63f);
        var gold = Paint("gold", 1, 0.56f, 0.04f);
        var river = Paint("river", 0.025f, 0.53f, 0.76f);

        // A stream crossed by a plank bridge.
        Box(oak, new(0, -0.55f, 0), new(6.6f, 0.5f, 4.8f));
        Box(grass, new(-1.1f, -0.15f, 0), new(4.4f, 0.3f, 4.8f));
        Box(grass, new(2.75f, -0.15f, 0), new(1.1f, 0.3f, 4.8f));
        Box(river, new(1.65f, -0.2f, 0), new(1.1f, 0.2f, 4.8f));
        for (int i = 0; i < 7; i++)
            Box(oak, new(0.9f + i * 0.25f, 0.06f, 1), new(0.22f, 0.12f, 0.9f));
        for (int i = 0; i < 4; i++)
            Box(cream, new(-0.6f, 0.025f, 0.56f + i * 0.5f), new(0.78f, 0.05f, 0.37f));

        void Tree(float x, float z, float height)
        {
            Box(oak, new(x, height / 4, z), new(0.18f, height / 2, 0.18f));
            Box(pine, new(x, height * 0.6f, z), new(0.84f, height * 0.48f, 0.84f));
            Box(pine, new(x, height * 0.92f, z), new(0.56f, height * 0.28f, 0.56f));
        }
        Tree(-2.6f, -1.6f, 2.1f);
        Tree(-2.55f, 0, 1.4f);
        Tree(2.7f, -1.55f, 1.8f);

        // Two small beds of red and yellow tulips.
        foreach (var bed in new[] { new Vector3(-2.7f, 0, 1.45f), new Vector3(0.26f, 0, 1.7f) })
        {
            for (int i = 0; i < 5; i++)
            {
                var plant = bed + new Vector3(i * 0.14f, 0, i % 2 * 0.27f);
                Box(pine, plant + new Vector3(0, 0.11f, 0), new(0.045f, 0.22f, 0.045f));
                Box(i % 2 == 0 ? brick : gold, plant + new Vector3(0, 0.26f, 0), new(0.14f));
            }
        }

        // A square turned 45 degrees forms the gable under the roof.
        const float slope = MathF.PI / 4;
        Box(cream, new(-0.6f, 1.2f, -0.6f), new(1.7f, 2.4f, 1.8f));
        Box(cream, new(-0.6f, 2.4f, -0.6f), new(1.2f, 1.2f, 1.79f), slope);
        Box(oak, new(-0.6f, 0.5f, 0.31f), new(0.64f, 1, 0.06f));
        Box(gold, new(-0.4f, 0.47f, 0.36f), new(0.09f));
        foreach (int side in new[] { -1, 1 })
        {
            Box(brick, new(-0.6f + side * 0.5f, 2.8f, -0.6f), new(1.54f, 0.17f, 2.16f), -side * slope);
            Box(oak, new(-0.6f + side * 0.86f, 1.45f, -0.6f), new(0.06f, 0.62f, 0.52f));
            Box(gold, new(-0.6f + side * 0.9f, 1.45f, -0.6f), new(0.04f, 0.46f, 0.36f));
            Box(oak, new(-0.6f + side * 0.92f, 1.45f, -0.6f), new(0.05f, 0.05f, 0.52f));
            Box(oak, new(-0.6f + side * 0.91f, 1.45f, -0.6f), new(0.05f, 0.62f, 0.05f));
        }

        // The sails inherit their parent's rotation, so only the hub needs to move.
        Box(oak, new(-0.6f, 2.38f, 0.46f), new(0.19f, 0.19f, 0.45f));
        var hub = world.Spawn(Transform3D.At(-0.6f, 2.38f, 0.69f));
        hub.Get<Transform3D>().Value.RotateZ(slope);
        Box(brick, new(0, 0, 0.08f), new(0.34f)).SetParent(hub);
        for (int i = 0; i < 4; i++)
        {
            var sail = world.Spawn(new Transform3D { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, i * MathF.PI / 2) });
            sail.SetParent(hub);
            Box(oak, new(0, 0.88f, 0), new(0.1f, 1.76f, 0.1f)).SetParent(sail);
            Box(gold, new(0.22f, 1.21f, 0), new(0.34f, 1.1f, 0.07f)).SetParent(sail);
        }
        return hub;
    }
}
