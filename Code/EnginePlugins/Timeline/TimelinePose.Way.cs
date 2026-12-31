// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Spatial;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Playing;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.Timeline;

/// <summary>Where a thing is at a time.</summary>
/// <param name="Place">In the world.</param>
/// <param name="Around">What its own place is told in then, as its parent moves too: a place of its own times this is one of the world.</param>
public readonly record struct WayPoint(Vector3 Place, Matrix4x4 Around);

/// <summary>The bones, or the entities, of a limb that a track holds.</summary>
/// <param name="Top">What it begins with; null for a limb of one bone.</param>
/// <param name="Middle">The elbow or the knee.</param>
/// <param name="End">What is held.</param>
/// <param name="On">What it is held on, in whose space its place is told; null for the scene.</param>
/// <param name="Figure">In whose space the joint points somewhere; one of no entity for the scene's.</param>
public readonly record struct LimbShown(BoneAt? Top, BoneAt Middle, BoneAt End, BoneAt? On, BoneAt Figure);

public sealed partial class TimelinePose
{
    /// <summary>The limb whose place a <see cref="Tracks.LimbTrack"/> of the timeline says that is shown, for a tool to take hold of it.</summary>
    /// <param name="track">The track's id.</param>
    /// <param name="played">The timeline that it is of, where that is one inside; null for the one that is shown.</param>
    /// <returns>Null where the track holds nothing, which <see cref="Problems"/> says why.</returns>
    public LimbShown? LimbOf(string track, Timeline? played = null) => IsShown && _timeline is { } shown ? shown.LimbIn(played ?? shown.Timeline, track) : null;

    /// <summary>
    /// The way of a thing, or of a bone of it, through the world: where what is shown has it at other times. Only what moves it, or what it hangs from, is worked out for them, so a way of hundreds of points is
    /// there while someone drags a key of it. The time that was shown is shown again afterwards.
    /// <code>
    /// pose.Show(timeline, player, 1.5f);
    /// Span&lt;WayPoint> way = stackalloc WayPoint[3];
    /// if (pose.TryWay(new BoneAt(camera), [0, 0.5f, 1], way)) …
    /// </code>
    /// </summary>
    /// <param name="times">In seconds.</param>
    /// <param name="way">Has a point for each of them.</param>
    /// <param name="around">What <see cref="WayPoint.Around"/> is to be of, for keys that are told in something else than what the thing hangs from; one of no entity for the scene.</param>
    /// <returns>False where nothing that is shown can move it, or it has no place.</returns>
    public bool TryWay(BoneAt thing, ReadOnlySpan<float> times, Span<WayPoint> way, BoneAt? around = null)
    {
        if (!IsShown || !world.Entities.IsAlive(thing.Entity)) return false;
        var things = new MovedThings(world, thing);
        if (around is { Entity.IsNone: false } other) things.Add(other);
        LiftAll();
        var moving = _timeline?.Moving(things) ?? [];
        var isPlaced = moving.Length > 0 || _clip?.CanMove(things) == true;
        for (var at = 0; at < times.Length && isPlaced; at++)
        {
            LayThose(moving, times[at]);
            if (things.HasBones && world.TryGetModule<SkeletonPoses>(out var poses)) poses.Update();
            isPlaced = TryPlace(thing, out way[at]);
            if (around is { } told) way[at] = way[at] with { Around = told.Entity.IsNone ? Matrix4x4.Identity : world.ModuleOrAdd<AvatarWorld>().WorldOf(told)?.ToMatrix() ?? Matrix4x4.Identity };
            Timelines.LiftLast(world);
            _clip?.Lift();
            for (var last = moving.Length - 1; last >= 0; last--) moving[last].Lift();
        }
        LayAll(Time);
        return isPlaced;
    }

    /// <summary>Has all that is shown stand at other times, one after the other, for a tool to take how it looks then. Afterwards the time that was shown is shown again.
    /// <code>pose.Visit([0, 0.5f], at => pictures[at] = ghosts.Take([robot]));</code></summary>
    /// <param name="times">In seconds.</param>
    /// <param name="stands">Told at each of them, by its place among the times. It may read the world and is not to change it.</param>
    /// <returns>False while nothing is shown.</returns>
    public bool Visit(ReadOnlySpan<float> times, Action<int> stands)
    {
        ArgumentNullException.ThrowIfNull(stands);
        if (!IsShown) return false;
        try
        {
            for (var at = 0; at < times.Length; at++)
            {
                LiftAll();
                LayAll(times[at]);
                stands(at);
            }
        }
        finally
        {
            LiftAll();
            LayAll(Time);
        }
        return true;
    }

    private void LayAll(float time)
    {
        _clip?.Lay(time);
        _timeline?.Lay(new TimelineMoment(time, Speed: 0, Leapt: true));
        Timelines.Settle(world);
    }

    private void LayThose(TrackPlaying[] moving, float time)
    {
        foreach (var track in moving) track.Lay(new TimelineMoment(time, Speed: 0, Leapt: true));
        _clip?.Lay(time);
        if (moving.Length > 0) Timelines.Settle(world);
    }

    private bool TryPlace(BoneAt thing, out WayPoint point)
    {
        point = default;
        if (thing.IsBone)
        {
            var places = world.ModuleOrAdd<AvatarWorld>();
            if (places.WorldOf(thing) is not { } bone || world.ModuleOrAdd<SkeletonPoses>().Of(thing.Entity) is not { } pose) return false;
            var above = places.WorldOf(new BoneAt(thing.Entity, pose.Skeleton.Bones[thing.Bone].Parent)) ?? BoneTransform.Identity;
            point = new(bone.Translation, above.ToMatrix());
            return true;
        }
        var parent = world.EntityOf(thing.Entity).Parent;
        if (world.ModuleOrAdd<Transforms3D>().TryWorldTransform(thing.Entity, out var placed))
        {
            var isInside = world.ModuleOrAdd<Transforms3D>().TryWorldTransform(parent.Id, out var above);
            point = new(placed.Position, isInside ? InPlaceOf(above.Position, above.Rotation, above.Scale) : Matrix4x4.Identity);
            return true;
        }
        if (!world.ModuleOrAdd<Transforms2D>().TryWorldTransform(thing.Entity, out var flat)) return false;
        var isOnAnother = world.ModuleOrAdd<Transforms2D>().TryWorldTransform(parent.Id, out var under);
        point = new(new Vector3(flat.Position, 0), isOnAnother ? InPlaceOf(new Vector3(under.Position, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, under.Rotation), new(under.ScaleX, under.ScaleY, 1)) : Matrix4x4.Identity);
        return true;
    }

    private static Matrix4x4 InPlaceOf(Vector3 position, Quaternion rotation, Vector3 scale) => new BoneTransform(position, rotation, scale).ToMatrix();
}
