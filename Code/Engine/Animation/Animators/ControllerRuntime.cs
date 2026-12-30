// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;

namespace Fluxion.Animation.Animators;

/// <summary>
/// A controller as a world plays it: the graph it plays (an override controller's base's), each clip of its clip
/// table found in its libraries, with an override controller's in place of the base's, and each layer's mask. Found on
/// the game's thread when first played, and again once a library it found them in changed; <see cref="Version"/> moves
/// on then, so the animators playing it bind their clips again.
/// </summary>
public sealed class ControllerRuntime : IDisposable
{
    private readonly ResourceManager _resources;
    private readonly List<Handle<AnimationLibrary>> _held = [];
    private Handle<AnimatorController> _baseHandle;
    private readonly AnimatorController? _base;
    private AnimationLibrary?[] _libraries = [];
    private int[] _revisions = [];
    private int _checkedFrame = -1;

    internal ControllerRuntime(AnimatorController asset, ResourceManager resources)
    {
        Asset = asset;
        _resources = resources;
        Graph = asset;
        if (asset.Base is { } basePath)
        {
            _baseHandle = resources.Load<AnimatorController>(basePath);
            _base = resources.Get(_baseHandle);
            if (_base is { IsOverride: false }) Graph = _base;
            else Log.Warning($"{asset.Source}: Base '{basePath}' is not a controller with a graph of its own. The controller plays nothing.");
        }
        Clips = new AnimationClip?[Graph.Clips.Length];
        ClipLibraries = new AnimationLibrary?[Graph.Clips.Length];
        LayerMasks = new AnimationMask?[Graph.Layers.Length];
        Resolve();
    }

    /// <summary>The controller the animator names.</summary>
    public AnimatorController Asset { get; }
    /// <summary>The graph it plays: the asset's own, or an override controller's base's.</summary>
    public AnimatorController Graph { get; }
    /// <summary>Each clip of the graph's clip table, as found: null for one no library has.</summary>
    public AnimationClip?[] Clips { get; }
    /// <summary>The library each clip was found in.</summary>
    public AnimationLibrary?[] ClipLibraries { get; }
    public AnimationMask?[] LayerMasks { get; }
    /// <summary>Moves on each time the clips are found again.</summary>
    public int Version { get; private set; }
    /// <summary>Whether its base was read again since, so that its graph is no more the one there is.</summary>
    internal bool IsStale => !_baseHandle.IsNone && !ReferenceEquals(_resources.Get(_baseHandle), _base);
    /// <summary>Whether a graph was found to play.</summary>
    public bool Playable => !Graph.IsOverride;

    /// <summary>The clips found again if a library changed since: looked at once a frame.</summary>
    internal void Check(int frame)
    {
        if (_checkedFrame == frame) return;
        _checkedFrame = frame;
        for (var at = 0; at < _libraries.Length; at++)
            if (!ReferenceEquals(_resources.Get(_held[at]), _libraries[at]) || (_libraries[at]?.Revision ?? -1) != _revisions[at])
            {
                Resolve();
                return;
            }
    }

    private void Resolve()
    {
        // The new handles are taken before the old go, so a library still held is not read again.
        var old = _held.ToArray();
        _held.Clear();
        // The graph's libraries first, then an override controller's own.
        var paths = new List<string>(Graph.Libraries);
        var ownFirst = paths.Count;
        if (!ReferenceEquals(Graph, Asset)) paths.AddRange(Asset.Libraries);
        _libraries = new AnimationLibrary?[paths.Count];
        _revisions = new int[paths.Count];
        for (var at = 0; at < paths.Count; at++)
        {
            var handle = _resources.Load<AnimationLibrary>(paths[at]);
            _held.Add(handle);
            _libraries[at] = _resources.Get(handle);
            _revisions[at] = _libraries[at]?.Revision ?? -1;
            if (_libraries[at] == null) Log.Warning($"{Asset.Source}: Animation library '{paths[at]}' could not be loaded: {_resources.ErrorOf(handle)}");
        }
        foreach (var handle in old) _resources.Release(handle);
        for (var at = 0; at < Graph.Clips.Length; at++)
        {
            var reference = Graph.Clips[at];
            (Clips[at], ClipLibraries[at]) = Find(reference, 0, Graph.Libraries.Length);
            if (Clips[at] == null) Log.Warning($"{Graph.Source}: Clip '{reference.Name}' was not found in the controller's libraries.");
        }
        foreach (var (original, with) in Asset.Overrides)
        {
            var (clip, library) = Find(with with { Library = with.Library < 0 ? -1 : ownFirst + with.Library }, ownFirst, _libraries.Length - ownFirst);
            if (clip == null)
            {
                Log.Warning($"{Asset.Source}: Clip '{with.Name}', which replaces '{original}', was not found in the controller's libraries.");
                continue;
            }
            var replaced = false;
            for (var at = 0; at < Graph.Clips.Length; at++)
            {
                if (Graph.Clips[at].Name != original) continue;
                Clips[at] = clip;
                ClipLibraries[at] = library;
                replaced = true;
            }
            if (!replaced) Log.Warning($"{Asset.Source}: Clip '{with.Name}' replaces '{original}', which the base controller does not play.");
        }
        for (var layer = 0; layer < Graph.Layers.Length; layer++) LayerMasks[layer] = MaskNamed(Graph.Layers[layer].Mask);
        Version++;
    }

    /// <summary>A clip by its reference: in the library it names, or the first from <paramref name="first"/> that has
    /// it.</summary>
    private (AnimationClip?, AnimationLibrary?) Find(ClipReference reference, int first, int count)
    {
        if (reference.Library >= 0)
        {
            var library = (uint)reference.Library < (uint)_libraries.Length ? _libraries[reference.Library] : null;
            return (library?.Find(reference.Name), library);
        }
        for (var at = first; at < first + count; at++)
            if (_libraries[at]?.Find(reference.Name) is { } clip) return (clip, _libraries[at]);
        return (null, null);
    }

    /// <summary>A layer's mask: the controller's own of the name, or the first library's that has one.</summary>
    private AnimationMask? MaskNamed(string name)
    {
        if (name.Length == 0) return null;
        foreach (var mask in Graph.Masks)
            if (mask.Name == name) return mask;
        foreach (var library in _libraries)
            if (library?.FindMask(name) is { } mask) return mask;
        Log.Warning($"{Graph.Source}: Mask '{name}' was not found in the controller or its libraries. The layer animates nothing.");
        return new AnimationMask(name);
    }

    private void Release()
    {
        foreach (var handle in _held) _resources.Release(handle);
        _held.Clear();
    }

    public void Dispose()
    {
        Release();
        if (!_baseHandle.IsNone) _resources.Release(_baseHandle);
        _baseHandle = default;
    }
}
