// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.World;

namespace Fluxion.Core.Spatial;

/// <summary>Where an entity is in the world, whatever it hangs from: its own <see cref="Transform3D"/> is in its parent's
/// space.
/// <code>
/// var lamp = Entity.FindPath("Ceiling/Lamp");
/// player.WorldPosition = lamp.WorldPosition;
/// turret.LookAt(player.WorldPosition);
/// var muzzle = turret.ToWorld(new Vector3(0, 0.2f, -1));   // a metre in front of the turret
/// </code>
/// Each goes up to the root as it is asked: one asked for many times in a frame is better kept. As the entities stand, not
/// interpolated between two fixed steps as they are drawn. An entity with no <see cref="Transform3D"/> has no place, and
/// asking for it throws.</summary>
public static class Places3D
{
    extension(Entity entity)
    {
        /// <summary>Where it is in the world, how it is turned and how large it is.</summary>
        public Transform3D WorldPlace =>
            TransformsOf(entity).TryWorldTransform(entity.Id, out var placed) ? placed : throw NoPlace(entity);

        /// <summary>Where it is in the world. Setting it leaves its turn and its scale.</summary>
        public Vector3 WorldPosition
        {
            get => TransformsOf(entity).TryWorldPosition(entity.Id, out var position) ? position : throw NoPlace(entity);
            set => entity.SetWorldPlace(value, entity.WorldPlace.Rotation);
        }

        /// <summary>How it is turned in the world. Setting it leaves its position and its scale.</summary>
        public Quaternion WorldRotation
        {
            get => entity.WorldPlace.Rotation;
            set => entity.SetWorldPlace(entity.WorldPlace.Position, value);
        }

        /// <summary>Puts it there in the world, turned so, its scale as it is.</summary>
        public void SetWorldPlace(Vector3 position, Quaternion rotation)
        {
            if (!TransformsOf(entity).TrySetWorld(entity.Id, position, rotation)) throw NoPlace(entity);
        }

        /// <summary>A point of its own space, scaled, turned and placed with it, in the world's.</summary>
        public Vector3 ToWorld(Vector3 point) => entity.WorldPlace.Apply(point);

        /// <summary>A point of the world, in its own space: with a negative z it is in front of it.</summary>
        public Vector3 ToLocal(Vector3 point) => entity.WorldPlace.Unapply(point);

        /// <summary>Turns it to face a point of the world with its -z, its +y as near to <paramref name="up"/> as it can be, the
        /// world's own up when none is given. A point where it stands leaves it as it was.</summary>
        public void LookAt(Vector3 target, Vector3? up = null)
        {
            var place = entity.WorldPlace;
            place.LookAt(target, up ?? Vector3.UnitY);
            entity.SetWorldPlace(place.Position, place.Rotation);
        }
    }

    private static Transforms3D TransformsOf(Entity entity) => entity.World.ModuleOrAdd<Transforms3D>();

    private static InvalidOperationException NoPlace(Entity entity) =>
        new($"{entity} has no place in the 3D world: no Transform3D, or a chain above it that is broken");
}
