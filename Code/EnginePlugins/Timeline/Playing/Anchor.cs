// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>A place on an entity, or on a bone of it, that goes wherever that does: asked by a track that is laid last (<see cref="LastPlaying"/>), it is where the others have it.</summary>
internal sealed class Anchor
{
    private readonly GameWorld _world;
    private readonly AvatarWorld _places;
    private readonly BoneAt _at;
    private readonly Vector3 _point;

    private Anchor(GameWorld world, BoneAt at, Vector3 point) => (_world, _places, _at, _point) = (world, world.ModuleOrAdd<AvatarWorld>(), at, point);

    /// <summary>Null for one that is not there, which the binder is told.</summary>
    /// <param name="bone">By its name in the model; empty for none.</param>
    /// <param name="humanoid">The same for a person's.</param>
    /// <param name="point">Beside it, as seen from it.</param>
    public static Anchor? Of(TrackBinder binder, string role, string bone, string humanoid, Vector3 point)
    {
        var entity = binder.RoleOf(role);
        if (entity.IsNone)
        {
            binder.Refuse(role.Length == 0 ? "a target has no role" : $"no entity has the role '{role}' of a target");
            return null;
        }
        return Find(binder, entity, bone, humanoid) is { } found ? new Anchor(binder.World, found, point) : null;
    }

    /// <summary>An entity, or the bone of it that is named; null for one that is not there, which the binder is told.</summary>
    public static BoneAt? Find(TrackBinder binder, EntityId entity, string bone, string humanoid)
    {
        if (bone.Length + humanoid.Length == 0) return new BoneAt(entity);
        if (binder.Rig.Bind(new AnimationTrack("", TrackProperties.Rotation) { Bone = bone, Humanoid = humanoid }, entity, out var problem) is not { } bound)
        {
            binder.Refuse($"{bone}{humanoid}: {problem.Reason()}");
            return null;
        }
        ref readonly var found = ref binder.Rig.SlotAt(bound.Slot);
        // A person's bone may be an entity of its own.
        return found.Kind == SlotKind.Bone ? new BoneAt(found.Entity, found.Index) : new BoneAt(found.Entity);
    }

    public BoneAt At => _at;

    public bool IsThere => _world.Entities.IsAlive(_at.Entity);

    /// <summary>Where it is in the world now; null while that has no place.</summary>
    public Vector3? Place => Placed?.Apply(_point);

    /// <summary>The entity or the bone itself, as it is in the world now.</summary>
    public BoneTransform? Placed => _places.WorldOf(_at);

    public void AddTo(MovedThings things) => things.Add(_at);
}
