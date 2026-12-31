// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>Where the bones and morphs of each bent mesh instance are this frame, as whatever animates it writes them:
/// the animation core, a script, a test. <see cref="Bones"/> hands over the skinning matrices (from the bind pose to
/// where each joint is now, in the instance's own space), <see cref="MorphWeights"/> each morph's weight; the
/// renderer bends the instance's vertices on the GPU once in the frame either was asked for, and not again until one
/// is.</summary>
public sealed class Deformations3D : WorldModule
{
    internal sealed class Entry
    {
        public Matrix4x4[] Bones = [];
        public int BoneCount;
        public float[] Weights = [];
        public int WeightCount;
        public int Revision;
    }

    /// <summary>Grows each time an entity's first entry is made or its last is removed: the meshes drawn bent are others.</summary>
    internal int Structure { get; private set; }
    /// <summary>Whose entries there are; none in the places between.</summary>
    internal ReadOnlySpan<EntityId> Owners => _owners;

    private Entry?[] _entries = new Entry?[64];
    private EntityId[] _owners = new EntityId[64];

    protected override void Initialize() { }

    /// <summary>The <paramref name="count"/> skinning matrices of <paramref name="entity"/>'s mesh, to write this
    /// frame; one for each joint its vertices name.</summary>
    public Span<Matrix4x4> Bones(EntityId entity, int count)
    {
        var entry = EntryOf(entity);
        if (entry.Bones.Length < count) entry.Bones = new Matrix4x4[count];
        entry.BoneCount = count;
        entry.Revision++;
        return entry.Bones.AsSpan(0, count);
    }

    /// <summary>The <paramref name="count"/> morph weights of <paramref name="entity"/>'s mesh, to write this frame.</summary>
    public Span<float> MorphWeights(EntityId entity, int count)
    {
        var entry = EntryOf(entity);
        if (entry.Weights.Length < count) entry.Weights = new float[count];
        entry.WeightCount = count;
        entry.Revision++;
        return entry.Weights.AsSpan(0, count);
    }

    /// <summary>The morph weights of <paramref name="entity"/>'s mesh set to <paramref name="weights"/>, and bent
    /// again only if they are not what they were.</summary>
    public void SetMorphWeights(EntityId entity, ReadOnlySpan<float> weights)
    {
        if (Find(entity) is { } held && held.WeightCount == weights.Length && weights.SequenceEqual(held.Weights.AsSpan(0, held.WeightCount))) return;
        weights.CopyTo(MorphWeights(entity, weights.Length));
    }

    /// <summary>A tool wants to know between two frames how what moved since the last one is bent now: whoever writes here does so at once.</summary>
    public event Action? Asked;

    internal void AskNow() => Asked?.Invoke();

    /// <summary>The entity is drawn as its mesh was made again.</summary>
    public void Remove(EntityId entity)
    {
        var index = (int)entity.Index;
        if (entity.IsNone || index >= _owners.Length || _owners[index] != entity) return;
        (_entries[index], _owners[index]) = (null, default);
        Structure++;
    }

    internal Entry? Find(EntityId entity)
    {
        var index = (int)entity.Index;
        return index < _owners.Length && _owners[index] == entity ? _entries[index] : null;
    }

    private Entry EntryOf(EntityId entity)
    {
        var index = (int)entity.Index;
        if (index >= _owners.Length)
        {
            var size = Math.Max(index + 1, _owners.Length * 2);
            Array.Resize(ref _owners, size);
            Array.Resize(ref _entries, size);
        }
        if (_owners[index] != entity || _entries[index] is null)
        {
            (_entries[index], _owners[index]) = (new Entry(), entity);
            Structure++;
        }
        return _entries[index]!;
    }
}
