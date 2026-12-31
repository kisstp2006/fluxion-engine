// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>A clip laid by itself over an entity and all under it.</summary>
internal sealed class ClipPose
{
    private readonly AnimationClip _clip;
    private readonly ClipBinding _binding;
    private readonly LaidSlot[] _laid;

    public ClipPose(TimelineStage stage, AnimationClip clip, EntityId root)
    {
        (_clip, _binding) = (clip, stage.Rig.Bind(clip, root));
        _laid = new LaidSlot[_binding.Count];
        for (var at = 0; at < _laid.Length; at++) _laid[at] = new LaidSlot(stage.World, stage.Rig, clip.Tracks[_binding.Tracks[at].Track], _binding.Tracks[at]);
        Problems = ProblemsOf(_binding).ToDictionary();
    }

    public IReadOnlyDictionary<string, string> Problems { get; }

    /// <summary>Why tracks of a clip move nothing, by their places in it.</summary>
    internal static IEnumerable<KeyValuePair<string, string>> ProblemsOf(ClipBinding binding) => binding.Problems.Select(static problem => KeyValuePair.Create(problem.Track.ToString(CultureInfo.InvariantCulture), problem.Problem.Reason()));

    public void Lay(float time)
    {
        for (var at = 0; at < _laid.Length; at++)
        {
            ref var bound = ref _binding.Tracks[at];
            _laid[at].Lay(AnimationRig.SampleTrack(_clip, bound, time, ref bound.Cursor));
        }
    }

    public void Lift()
    {
        for (var at = _laid.Length - 1; at >= 0; at--) _laid[at].Lift();
    }

    public bool CanMove(IReadOnlySet<EntityId> things, bool hasBones) => Array.Exists(_laid, laid => laid.IsPlaceOf(things, hasBones));

    public string? ValueOf(EntityId entity, string part, string field) => Array.Exists(_laid, laid => laid.Moves(entity, part, field)) ? "" : null;
}
