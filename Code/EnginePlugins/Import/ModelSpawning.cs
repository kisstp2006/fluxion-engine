// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Import;

/// <summary>A model on its way into a world over several frames, for one too large to be made in one without a halt:
/// <see cref="ModelScenes.SpawnInSteps"/> begins it, and the game goes on with it each frame for as long as it can spare.
/// Its meshes and pictures are taken onto the graphics card first. What is made so far is in the world and drawn; a game that wants to show it whole keeps <see cref="Root"/> switched off
/// until it is done.</summary>
/// <remarks>The model is held, though another is read in its place, until all of it is made, its root is found gone or this is disposed:
/// one that is not gone on with to its end is to be disposed.</remarks>
public sealed class ModelSpawning : IDisposable
{
    /// <summary>How much of <see cref="Progress"/> is the graphics card's, where the model is drawn.</summary>
    private const float ReadyShare = 0.5f;

    private readonly ModelResource _model;
    private readonly IEnumerator<float> _steps;
    private float _ready = 1;

    internal ModelSpawning(Entity root, ModelResource model, IEnumerable<float> steps)
    {
        (Root, _model, _steps) = (root, model, steps.GetEnumerator());
        if (model.Renderer is not null) _ready = 0;
        model.BeginMaking();
    }

    /// <summary>What all of the model hangs from.</summary>
    public Entity Root { get; }

    /// <summary>How much of it is made, nought to one.</summary>
    public float Progress { get; private set; }

    /// <summary>Whether no more of it is made: all of it is there, its root is gone, or it was let go of.</summary>
    public bool Finished { get; private set; }

    /// <summary>Makes more of the model, for about <paramref name="time"/> and never less than a part of it; whether all of it is
    /// made. One whose root is gone is done with.</summary>
    public bool Continue(TimeSpan time)
    {
        if (Finished) return true;
        var started = Stopwatch.GetTimestamp();
        var share = _model.Renderer is null ? 0 : ReadyShare;
        try
        {
            if (_ready < 1 && Root.IsAlive)
            {
                _ready = _model.Renderer!.Ready(_model.DrawnMeshes, time);
                Progress = _ready * share;
                if (_ready < 1 || Stopwatch.GetElapsedTime(started) >= time) return false;
            }
            while (Root.IsAlive && _steps.MoveNext())
            {
                Progress = share + (1 - share) * _steps.Current;
                if (Stopwatch.GetElapsedTime(started) >= time) return false;
            }
        }
        catch
        {
            Dispose();
            throw;
        }
        Dispose();
        Progress = 1;
        return true;
    }

    /// <summary>Makes no more of it and lets go of the model. What is made of it stays under <see cref="Root"/>.</summary>
    public void Dispose()
    {
        if (Finished) return;
        Finished = true;
        _steps.Dispose();
        _model.EndMaking();
    }
}
