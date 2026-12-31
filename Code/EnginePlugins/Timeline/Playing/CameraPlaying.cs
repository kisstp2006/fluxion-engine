// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Has the world be seen through the camera of each shot.</summary>
internal sealed class CameraPlaying : TrackPlaying
{
    private readonly GameWorld _world;
    private readonly CameraTrack _track;
    /// <summary>The camera of each shot; none for one whose role nobody has.</summary>
    private readonly EntityId[] _cameras;
    private readonly LaidCuts _cuts;

    private CameraPlaying(CameraTrack track, TrackBinder binder, EntityId[] cameras) => (_world, _track, _cameras, _cuts) = (binder.World, track, cameras, binder.World.ModuleOrAdd<LaidCuts>());

    public static TrackPlaying? Of(CameraTrack track, TrackBinder binder)
    {
        if (track.Blocks.Count == 0) return binder.Refuse("the track has no shots");
        EntityId[] cameras = [.. track.Blocks.Select(shot => shot.Camera.Length == 0 ? default : binder.RoleOf(shot.Camera))];
        // The others are seen all the same.
        if (Array.FindIndex(cameras, static camera => camera.IsNone) is >= 0 and var missing)
            binder.Refuse(track.Blocks[missing].Camera is { Length: > 0 } role ? $"no entity has the role '{role}' of a camera" : "a shot has no camera");
        return cameras.All(static camera => camera.IsNone) ? null : new CameraPlaying(track, binder, cameras);
    }

    public override bool StillFits => Array.TrueForAll(_cameras, camera => camera.IsNone || _world.Entities.IsAlive(camera));

    public override bool CanMove(IReadOnlySet<EntityId> things, bool hasBones) => false;

    public override void Lay(in TimelineMoment moment)
    {
        if (_track.ShotAt(moment.Time) is >= 0 and var shot && !_cameras[shot].IsNone) _cuts.Ask(this, shot, _cameras[shot]);
    }

    public override void PutBack() => _cuts.LetGo(this);

    public override void Leave() => _cuts.Keep(this);
}

/// <summary>Which shot the timelines of a world have it seen in. A cut is no small thing for what draws the world, so it is made once all were laid, where the last to ask has the last
/// word.</summary>
internal sealed class LaidCuts : WorldModule
{
    private readonly record struct Shot(CameraPlaying By, int Place);

    /// <summary>What is seen now, and what is to be; null for no shot of a timeline's.</summary>
    private Shot? _seen, _asked;
    private EntityId _camera;

    protected override void Initialize() { }

    private CameraCuts Cuts => World.ModuleOrAdd<CameraCuts>();

    public void Ask(CameraPlaying by, int place, EntityId camera) => (_asked, _camera) = (new(by, place), camera);

    public void Settle()
    {
        var asked = _asked;
        _asked = null;
        if (asked == _seen) return;
        if (asked is null) Cuts.LetGo();
        else Cuts.CutTo(_camera);
        _seen = asked;
    }

    /// <summary>Leaves it to the cameras again, if it is seen as this one has it.</summary>
    public void LetGo(CameraPlaying by)
    {
        if (_asked?.By == by) _asked = null;
        if (_seen?.By != by) return;
        _seen = null;
        Cuts.LetGo();
    }

    /// <summary>The camera that this one has now sees from now on, until something else is said.</summary>
    public void Keep(CameraPlaying by)
    {
        if (_asked?.By == by) Settle();
        if (_seen?.By == by) _seen = null;
    }
}
