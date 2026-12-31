// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Spatial;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Has the lens of a camera be as far as the thing that is to be sharp, once that and the camera are where the other tracks have them.</summary>
internal sealed class FocusPlaying : LastPlaying
{
    private const string LensPart = "DepthOfField3D", DistanceField = "focus_distance", TargetField = "target";
    /// <summary>In metres: what is behind the camera is no nearer.</summary>
    private const float Nearest = 0.01f;

    /// <summary>A camera with what is laid over its lens.</summary>
    /// <param name="Target">What the camera follows by itself, which is nothing meanwhile.</param>
    private readonly record struct Lens(EntityId Camera, LaidSlot Distance, LaidBytes Target);

    private readonly FocusTrack _track;
    private readonly AnimationRig _rig;
    private readonly TrackBinder _binder;
    private readonly Transforms3D _transforms;
    /// <summary>By the blocks; null for one that is not there.</summary>
    private readonly Anchor?[] _targets;
    private readonly EntityId[] _cameras;
    private readonly Lens[] _lenses;
    private readonly byte[] _noTarget;

    private FocusPlaying(FocusTrack track, TrackBinder binder, EntityId[] cameras, Anchor?[] targets, Lens[] lenses, byte[] noTarget) : base(binder.World)
    {
        (_track, _binder, _rig, _cameras, _targets, _lenses, _noTarget) = (track, binder, binder.Rig, cameras, targets, lenses, noTarget);
        _transforms = binder.World.ModuleOrAdd<Transforms3D>();
    }

    public static TrackPlaying? Of(FocusTrack track, TrackBinder binder)
    {
        if (track.Blocks.Count == 0) return binder.Refuse("the track has no targets");
        if (PropertyField.ResolveWhole($"{LensPart}.{TargetField}", out var problem) is not { } target) return binder.Refuse($"{LensPart}.{TargetField}: {problem.Reason()}");
        var (cameras, lenses) = (CamerasOf(track, binder), new List<Lens>());
        foreach (var camera in cameras)
        {
            binder.Entity = camera;
            if (LaidSlot.Of(binder, $"{LensPart}.{DistanceField}") is { } distance) lenses.Add(new(camera, distance, new(binder.World, camera, target)));
        }
        if (lenses.Count == 0) return binder.Why is null ? binder.Refuse("the timeline has no shot whose camera could be sharp") : null;
        // Of the cameras of all shots some may blur nothing.
        var whyNoLens = track.Role.Length == 0 ? null : binder.Why;
        binder.Why = null;
        // A target that is missing is told of, and the others are sharp all the same.
        Anchor?[] targets = [.. track.Blocks.Select(block => Anchor.Of(binder, block.Target, block.Bone, block.Humanoid, block.Point))];
        binder.Why = whyNoLens ?? binder.Why;
        return targets.All(static found => found is null) ? null : new FocusPlaying(track, binder, cameras, targets, [.. lenses], new byte[target.Size]);
    }

    /// <summary>The camera of the track, or those of all shots.</summary>
    private static EntityId[] CamerasOf(FocusTrack track, TrackBinder binder)
    {
        if (track.Role.Length > 0) return [binder.Entity];
        var shots = binder.Timeline.Timeline.Tracks.OfType<CameraTrack>().Where(static cuts => !cuts.IsOff).SelectMany(static cuts => cuts.Blocks);
        return [.. shots.Where(static shot => shot.Camera.Length > 0).Select(shot => binder.RoleOf(shot.Camera)).Where(static camera => !camera.IsNone).Distinct()];
    }

    public override bool StillFits => _binder.Rig == _rig && Array.TrueForAll(_targets, static target => target?.IsThere != false);

    /// <summary>Another shot may have come, with a camera that is to be sharp too.</summary>
    public override bool FindsMore => _track.Role.Length == 0 && !CamerasOf(_track, _binder).AsSpan().SequenceEqual(_cameras);

    public override bool CanMove(IReadOnlySet<EntityId> things, bool hasBones) => false;

    public override void LayLast(in TimelineMoment moment)
    {
        var (to, from, share) = _track.At(moment.Time);
        if (to < 0 || _targets[to]?.Place is not { } place) return;
        var before = from < 0 ? null : _targets[from]?.Place;
        foreach (var (camera, distance, target) in _lenses)
        {
            if (!_transforms.TryWorldTransform(camera, out var from3D)) continue;
            var far = Along(place, from3D);
            // How far a thing is blurred goes by one over the distance: so both ends of the way look alike.
            if (before is { } first && share < 1) far = 1 / float.Lerp(1 / Along(first, from3D), 1 / far, share);
            distance.Lay(TrackValue.Of(far));
            target.Lay(_noTarget);
        }
    }

    /// <summary>How far along a camera's view a place is.</summary>
    private static float Along(Vector3 place, in Transform3D camera) => MathF.Max(Vector3.Dot(place - camera.Position, camera.Forward), Nearest);

    public override void LiftFirst()
    {
        foreach (var lens in _lenses)
        {
            lens.Target.Lift();
            lens.Distance.Lift();
        }
    }

    public override void LeaveLast()
    {
        foreach (var lens in _lenses)
        {
            lens.Distance.Leave();
            lens.Target.Leave();
        }
    }

    public override string? ValueOf(EntityId entity, string part, string field)
    {
        foreach (var lens in _lenses)
            if (lens.Distance.Moves(entity, part, field) || lens.Target.IsLaid && entity == lens.Camera && part == LensPart && field == TargetField) return "";
        return null;
    }
}
