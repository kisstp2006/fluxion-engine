// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Scripting;

namespace Fluxion.Core.Resources;

/// <summary>A loaded <typeparamref name="T"/> as a component can hold it: a slot and that slot's generation, laid out
/// as the Zig engine's texture and font handles were. Once the resource is let go, its old handles find nothing rather
/// than whatever takes the slot next; all zeros is no resource. A scene saves the asset's <c>uid://</c> in its place.
/// <code>
/// var hero = game.Resources.Load&lt;Texture&gt;(GameAssets.Art.Hero);
/// entity.Add(new Sprite { Texture = hero });
/// </code>
/// A script holds it by its bits, the slot low and the generation high, as a component's field holds it.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct Handle<T> : IEquatable<Handle<T>>, IScriptHandle<Handle<T>> where T : class
{
    private const int GenerationShift = 32;

    public readonly uint Index;
    /// <summary>Never 0 for a resource: 0 is no resource.</summary>
    public readonly uint Generation;

    internal Handle(uint index, uint generation)
    {
        Index = index;
        Generation = generation;
    }

    public static Handle<T> None => default;

    static Handle<T> IScriptHandle<Handle<T>>.FromHandle(ulong handle) => new((uint)handle, (uint)(handle >> GenerationShift));

    ulong IScriptHandle<Handle<T>>.Handle => Index | (ulong)Generation << GenerationShift;

    public bool IsNone => Generation == 0;

    public bool Equals(Handle<T> other) => Index == other.Index && Generation == other.Generation;
    public override bool Equals(object? other) => other is Handle<T> handle && Equals(handle);
    public override int GetHashCode() => HashCode.Combine(Index, Generation);
    public static bool operator ==(Handle<T> left, Handle<T> right) => left.Equals(right);
    public static bool operator !=(Handle<T> left, Handle<T> right) => !left.Equals(right);
    public override string ToString() => IsNone ? $"no {typeof(T).Name}" : $"{typeof(T).Name} {Index}:{Generation}";
}

/// <summary>Where a resource is on its way.</summary>
public enum ResourceState : byte
{
    /// <summary>No resource: a handle of none, or of one let go.</summary>
    None,
    /// <summary>Being read and made, on a loading thread and then on the game's.</summary>
    Loading,
    Ready,
    /// <summary>It could not be had: <see cref="ResourceManager.ErrorOf{T}"/> says why.</summary>
    Failed,
}

/// <summary>How far the loads started in the background have got, from the first of a batch to the last.</summary>
public readonly record struct LoadingReport(int Pending, int Done, int Failed)
{
    /// <summary>Done or failed over all of the batch, 1 with nothing loading: what a loading bar shows.</summary>
    public float Progress => Pending + Done + Failed == 0 ? 1f : (float)(Done + Failed) / (Pending + Done + Failed);
    public bool Finished => Pending == 0;
}
