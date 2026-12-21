// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Animation.Clips;

/// <summary>What a player plays by its place in a library: a clip, or a blend space of them.</summary>
public readonly struct Playable
{
    public readonly AnimationClip? Clip;
    public readonly BlendSpace? Space;

    public Playable(AnimationClip clip) => Clip = clip;
    public Playable(BlendSpace space) => Space = space;

    public bool IsNone => Clip == null && Space == null;
    public string Name => Clip?.Name ?? Space?.Name ?? "";

    /// <summary>How long it lasts in its player's time: a clip's seconds; a blend space goes from nought to one, its
    /// clips in step.</summary>
    public float Length => Clip?.Length ?? (Space != null ? 1 : 0);

    public LoopMode Loop => Clip?.Loop ?? Space?.Loop ?? LoopMode.None;
}

/// <summary>
/// An <c>.anim</c> file, or a model's <c>#animations</c>: clips, blend spaces of them and masks a layer moves only
/// what is in. A player plays one of its clips or spaces by its place among them, clips first; a change is followed by
/// <see cref="Touched"/>, so players bind their tracks again.
/// </summary>
public sealed class AnimationLibrary(string source)
{
    /// <summary>The file it was read from, or the name it was made under.</summary>
    public string Source { get; set; } = source;
    public List<AnimationClip> Clips { get; } = [];
    public List<BlendSpace> BlendSpaces { get; } = [];
    public List<AnimationMask> Masks { get; } = [];
    /// <summary>Moved on by every change made known: what a player binding its tracks looks at.</summary>
    public int Revision { get; private set; }

    private Lookup? _lookup;

    /// <summary>What it plays and its masks by their names' numbers, and each space's clips: found again after a
    /// change made known, then read by any thread.</summary>
    private sealed class Lookup(int revision)
    {
        public readonly int Revision = revision;
        public readonly Dictionary<int, Playable> Playables = [];
        public readonly Dictionary<int, int> Masks = [];
        public readonly Dictionary<BlendSpace, AnimationClip?[]> PointClips = new(ReferenceEqualityComparer.Instance);
    }

    /// <summary>A change is done: players bind their tracks again.</summary>
    public void Touched() => Revision++;

    public AnimationClip? Find(string name) => Clips.Find(clip => clip.Name == name);
    public BlendSpace? FindSpace(string name) => BlendSpaces.Find(space => space.Name == name);
    public AnimationMask? FindMask(string name) => Masks.Find(mask => mask.Name == name);

    /// <summary>The clip's place among the clips, or -1.</summary>
    public int IndexOf(string name) => Clips.FindIndex(clip => clip.Name == name);

    /// <summary>The mask's place among the masks, or -1.</summary>
    public int MaskIndexOf(string name) => Masks.FindIndex(mask => mask.Name == name);

    /// <summary>How many things it plays: its clips, then its blend spaces.</summary>
    public int PlayableCount => Clips.Count + BlendSpaces.Count;

    /// <summary>The place of what it plays by <paramref name="name"/>, a clip before a space; -1 for none.</summary>
    public int PlayableIndex(string name)
    {
        var clip = IndexOf(name);
        if (clip >= 0) return clip;
        var space = BlendSpaces.FindIndex(held => held.Name == name);
        return space < 0 ? -1 : Clips.Count + space;
    }

    /// <summary>What it plays at <paramref name="index"/>: none past them all.</summary>
    public Playable PlayableAt(int index)
    {
        if ((uint)index < (uint)Clips.Count) return new Playable(Clips[index]);
        index -= Clips.Count;
        return (uint)index < (uint)BlendSpaces.Count ? new Playable(BlendSpaces[index]) : default;
    }

    public string NameOf(int playable) => PlayableAt(playable).Name;

    public AnimationClip AddClip(string name)
    {
        var clip = new AnimationClip(name);
        Clips.Add(clip);
        Touched();
        return clip;
    }

    public void RemoveClip(int at)
    {
        Clips.RemoveAt(at);
        Touched();
    }

    public void RenameClip(int at, string name)
    {
        Clips[at].Name = name;
        Touched();
    }

    /// <summary>The clip of each of <paramref name="space"/>'s first <see cref="BlendSpace.MaxPoints"/> points, null
    /// where the library has none of its name.</summary>
    public ReadOnlySpan<AnimationClip?> PointClips(BlendSpace space) =>
        LookupNow().PointClips.TryGetValue(space, out var clips) ? clips : [];

    /// <summary>What it plays by the number <see cref="AnimationNames"/> keeps its name by: none for none.</summary>
    public Playable PlayableNamed(int name) => LookupNow().Playables.TryGetValue(name, out var found) ? found : default;

    /// <summary>The place of the mask by the number its name is kept by, or -1.</summary>
    public int MaskNamed(int name) => LookupNow().Masks.TryGetValue(name, out var found) ? found : -1;

    private Lookup LookupNow()
    {
        var held = Volatile.Read(ref _lookup);
        if (held != null && held.Revision == Revision) return held;
        lock (Clips)
        {
            held = _lookup;
            if (held != null && held.Revision == Revision) return held;
            held = new Lookup(Revision);
            for (var at = BlendSpaces.Count - 1; at >= 0; at--) held.Playables[AnimationNames.Intern(BlendSpaces[at].Name)] = new Playable(BlendSpaces[at]);
            for (var at = Clips.Count - 1; at >= 0; at--) held.Playables[AnimationNames.Intern(Clips[at].Name)] = new Playable(Clips[at]);
            for (var at = Masks.Count - 1; at >= 0; at--) held.Masks[AnimationNames.Intern(Masks[at].Name)] = at;
            foreach (var space in BlendSpaces)
            {
                var clips = new AnimationClip?[Math.Min(space.Points.Count, BlendSpace.MaxPoints)];
                for (var at = 0; at < clips.Length; at++) clips[at] = Find(space.Points[at].Animation);
                held.PointClips[space] = clips;
            }
            Volatile.Write(ref _lookup, held);
            return held;
        }
    }

    /// <summary>How many seconds it lasts where a blend space is blended at <paramref name="blend"/>: its clips'
    /// lengths, each as far as it is played.</summary>
    public float SecondsOf(Playable playable, Vector2 blend)
    {
        if (playable.Clip != null) return playable.Clip.Length;
        if (playable.Space == null) return 0;
        var clips = PointClips(playable.Space);
        Span<float> weights = stackalloc float[clips.Length];
        playable.Space.WeightsAt(blend, weights);
        var seconds = 0f;
        for (var at = 0; at < clips.Length; at++) seconds += (clips[at]?.Length ?? 0) * weights[at];
        return seconds;
    }

    /// <summary>How fast a player's time goes through it as its seconds go: one for a clip, and one over how long a
    /// blend space lasts.</summary>
    public float RateOf(Playable playable, Vector2 blend)
    {
        if (playable.Space == null) return 1;
        var seconds = SecondsOf(playable, blend);
        return seconds > 0 ? 1 / seconds : 0;
    }
}
