// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Import;

/// <summary>A model on its way into a world over several frames, for one too large to be made in one without a halt:
/// <see cref="ModelScenes.SpawnInSteps"/> begins it, and the game goes on with it each frame for as long as it can spare.
/// What is made so far is in the world and drawn; a game that wants to show it whole keeps <see cref="Root"/> switched off
/// until it is done.</summary>
public sealed class ModelSpawning
{
    private readonly IEnumerator<float> _steps;

    internal ModelSpawning(Entity root, IEnumerable<float> steps) => (Root, _steps) = (root, steps.GetEnumerator());

    /// <summary>What all of the model hangs from.</summary>
    public Entity Root { get; }

    /// <summary>How much of it is made, nought to one.</summary>
    public float Progress { get; private set; }

    /// <summary>Whether all of it is made.</summary>
    public bool Finished { get; private set; }

    /// <summary>Makes more of the model, for about <paramref name="time"/> and never less than a part of it; whether all of it is
    /// made. One whose root is gone is done with.</summary>
    public bool Continue(TimeSpan time)
    {
        var started = Stopwatch.GetTimestamp();
        while (!Finished)
        {
            Finished = !Root.IsAlive || !_steps.MoveNext();
            Progress = Finished ? 1 : _steps.Current;
            if (Stopwatch.GetElapsedTime(started) >= time) break;
        }
        return Finished;
    }
}
