// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace Fluxion.Core.Files;

/// <summary>What is read once and shared by all who ask for it, on any thread, for as long as one of them holds it: a picture or a shader
/// that a hundred materials name. What cannot be read is tried again by the next who asks.
/// <code>
/// var pictures = new SharedReads&lt;string, Picture&gt;(path => Decode(files.ReadBytes(path)));
/// var bark = pictures.Of("res://trees/bark.png");
/// </code></summary>
public sealed class SharedReads<TKey, T>(Func<TKey, T> read) where TKey : notnull where T : class
{
    /// <summary>Read by the first to ask, whom the others wait for.</summary>
    private sealed class Reading(Func<TKey, T> read, TKey key)
    {
        private readonly Lock _guard = new();
        private T? _read;

        public T Take()
        {
            lock (_guard) return _read ??= read(key);
        }
    }

    private readonly ConcurrentDictionary<TKey, WeakReference<Reading>> _readings = new();
    /// <summary>Each reading kept for as long as what it gave, so that the next to ask finds both or neither.</summary>
    private readonly ConditionalWeakTable<T, Reading> _kept = new();

    public T Of(TKey key)
    {
        while (true)
        {
            var fresh = new Reading(read, key);
            var held = _readings.GetOrAdd(key, static (_, reading) => new WeakReference<Reading>(reading), fresh);
            if (!held.TryGetTarget(out var reading) && !_readings.TryUpdate(key, new WeakReference<Reading>(reading = fresh), held)) continue;
            var shared = reading.Take();
            _kept.AddOrUpdate(shared, reading);
            return shared;
        }
    }

    /// <summary>Forgets what was read of what changed: who asks next has it read again.</summary>
    public void Forget(Func<TKey, bool> which)
    {
        ArgumentNullException.ThrowIfNull(which);
        foreach (var key in _readings.Keys)
            if (which(key)) _readings.TryRemove(key, out _);
    }
}
