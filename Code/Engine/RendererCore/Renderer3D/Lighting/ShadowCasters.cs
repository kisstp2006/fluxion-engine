// SPDX-License-Identifier: MIT OR Apache-2.0

namespace Fluxion.Renderer3D;

/// <summary>Which instances have stood still long enough that their shadows are kept in the still atlas, drawn again
/// only where one of them changes, and which move and are drawn every frame over a copy of it: as a bit for each
/// instance for the GPU, and the spheres where the still ones changed this frame.</summary>
internal sealed class ShadowCasters
{
    /// <summary>How many frames an instance stands still before its shadow is kept.</summary>
    public const int StillAfterFrames = 30;

    private Vector4[] _stillSpheres = new Vector4[1024];
    /// <summary>A bit for each slot that moves.</summary>
    private uint[] _bits = new uint[32];
    private int _layout = -1;
    /// <summary>The scene's frame these were last brought up to: a view may draw fewer frames than the scene has.</summary>
    private long _frame;
    private readonly List<int> _moved = [], _restyled = [];

    /// <summary>The slots moving now.</summary>
    public List<int> Moving { get; } = new(256);
    /// <summary>Where a still instance's shadow changed this frame: it came, went, or started or stopped moving.</summary>
    public List<Vector4> Changed { get; } = new(256);
    /// <summary>Whether every still shadow must be drawn again: the instances were laid out anew.</summary>
    public bool AllChanged { get; private set; }
    public bool BitsChanged { get; private set; }
    // The still round tests one bit per instance. The moving round walks only the
    // listed slots, even when the atlas is split into many jobs.
    public int UploadWords => Words + 1 + Moving.Count;
    private uint[] _upload = [];
    public ReadOnlySpan<uint> Pack()
    {
        if (_upload.Length < UploadWords) Array.Resize(ref _upload, Math.Max(UploadWords, _upload.Length * 2));
        _upload[0] = (uint)Words + 1;
        _bits.AsSpan(0, Words).CopyTo(_upload.AsSpan(1));
        for (var i = 0; i < Moving.Count; i++) _upload[Words + 1 + i] = (uint)Moving[i];
        return _upload.AsSpan(0, UploadWords);
    }
    public int Words { get; private set; }
    /// <summary>The scene's frame they were brought up to before this one.</summary>
    private long _before;

    /// <summary>Whether an instance has another shape or material than last time, wherever it stands.</summary>
    public bool LooksNew(GpuScene scene, int slot) => scene.LooksChangedFrame(slot) > _before;

    public void Update(GpuScene scene)
    {
        Changed.Clear();
        AllChanged = false;
        BitsChanged = false;
        var count = scene.Count;
        Words = Math.Max(SlotBits.IntsFor(count), 1);
        if (count > _stillSpheres.Length || Words > _bits.Length)
        {
            var size = Math.Max(count, _stillSpheres.Length * 2);
            Array.Resize(ref _stillSpheres, size);
            Array.Resize(ref _bits, Math.Max(SlotBits.IntsFor(size), Words));
        }
        var frame = scene.Frame;
        var since = _before = _frame;
        _frame = frame;
        if (scene.Layout != _layout)
        {
            _layout = scene.Layout;
            AllChanged = true;
            BitsChanged = true;
            Moving.Clear();
            Array.Clear(_bits);
            for (var slot = 0; slot < count; slot++)
            {
                var moving = frame - scene.ChangedFrame(slot) < StillAfterFrames;
                _stillSpheres[slot] = moving ? default : scene.Instances[slot].Sphere;
                if (!moving) continue;
                Moving.Add(slot);
                _bits.Set(slot, true);
            }
            return;
        }
        scene.ChangedSince(since, _moved, _restyled);
        foreach (var slot in _moved) Start(slot, count);
        // A still caster shown, hidden or restyled in place: its shadow drawn again where it stands.
        foreach (var slot in _restyled)
            if (slot < count && !_bits.Has(slot) && scene.Instances[slot].Sphere.W > 0) Changed.Add(scene.Instances[slot].Sphere);
        for (var at = Moving.Count - 1; at >= 0; at--)
        {
            var slot = Moving[at];
            if (slot < count && frame - scene.ChangedFrame(slot) < StillAfterFrames) continue;
            Moving[at] = Moving[^1];
            Moving.RemoveAt(Moving.Count - 1);
            if (slot >= count) continue;
            _bits.Set(slot, false);
            BitsChanged = true;
            var sphere = scene.Instances[slot].Sphere;
            _stillSpheres[slot] = sphere;
            if (sphere.W > 0) Changed.Add(sphere);
        }
    }

    private void Start(int slot, int count)
    {
        if (slot >= count || _bits.Has(slot)) return;
        _bits.Set(slot, true);
        BitsChanged = true;
        Moving.Add(slot);
        if (_stillSpheres[slot].W > 0) Changed.Add(_stillSpheres[slot]);
        _stillSpheres[slot] = default;
    }
}
