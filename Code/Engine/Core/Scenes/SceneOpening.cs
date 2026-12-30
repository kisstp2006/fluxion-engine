// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>A scene on its way into a world over many frames, for one too large to be opened in one without a halt:
/// <see cref="Scene.Begin"/> begins it, and its owner goes on with it each frame for as long as it can spare. Its files are read on the
/// loading threads, and then its entities are made, a few at a time. What it makes in the end is what <see cref="Scene.Load"/> makes.
/// <code>
/// using var opening = Scene.Begin(world, text, new SceneLoadOptions { Files = files, Resources = resources }, path);
/// // each frame:
/// if (opening.Continue(TimeSpan.FromMilliseconds(8))) Show(world);
/// else bar.Value = opening.Progress;
/// </code></summary>
/// <remarks>Nothing of it is there for the rest of the world before all of it is: until then its entities are switched off, and are found
/// neither by name nor by UUID nor in their groups, and no script of it has started. A world opened
/// <see cref="SceneLoadOptions.WithoutCode"/> stands still, so there they are to be seen as they are made.</remarks>
public sealed class SceneOpening : IDisposable
{
    /// <summary>How much of <see cref="Progress"/> is the reading of the files, and how much the taking in of what was read.</summary>
    private const float ReadingShare = 0.5f, ReadyingShare = 0.1f;

    private readonly GameWorld _world;
    private readonly FilesOnTheirWay? _files;
    private readonly SceneReader _reader;
    private readonly IEnumerator<float> _steps;
    private readonly ResourceManager? _resources;
    /// <summary>What it has loaded: its world's, once all of it is there.</summary>
    private readonly HeldResources _held = new();
    private bool _areFilesHere, _isAtWork, _isLetGo;
    private float _made;

    internal SceneOpening(GameWorld world, SceneReader reader, IEnumerable<float> steps, FilesOnTheirWay? files, ResourceManager? resources)
    {
        (_world, _reader, _steps, _files, _resources) = (world, reader, steps.GetEnumerator(), files, resources);
        _areFilesHere = files is null;
    }

    /// <summary>How much of it is done, nought to one: its files, and then its entities.</summary>
    public float Progress
    {
        get
        {
            if (Finished) return 1;
            var before = _files is null ? 0 : ReadingShare + ReadyingShare;
            return _areFilesHere ? before + _made * (1 - before) : _files!.Progress * ReadingShare + _files.Readied * ReadyingShare;
        }
    }

    /// <summary>The file it waits for; null where it waits for none.</summary>
    public string? Current => Finished || _isLetGo ? null : _files?.Current;

    /// <summary>Whether all of it is there.</summary>
    public bool Finished { get; private set; }

    /// <summary>The entities that hang from nothing in it; empty until all of it is there.</summary>
    public IReadOnlyList<Entity> Roots { get; private set; } = [];

    /// <summary>Goes on with it for about <paramref name="time"/>, and never less than a step; whether all of it is there. A step is an
    /// entity or a few, and a model's file is made ready in one. <see cref="Timeout.InfiniteTimeSpan"/> does all of it. What is wrong with
    /// the scene is thrown as <see cref="Scene.Load"/> throws it, and nothing of it is left.</summary>
    public bool Continue(TimeSpan time)
    {
        if (Finished) return true;
        ObjectDisposedException.ThrowIf(_isLetGo, this);
        var isWhole = time == Timeout.InfiniteTimeSpan;
        var until = isWhole ? long.MaxValue : Stopwatch.GetTimestamp() + (long)(time.TotalSeconds * Stopwatch.Frequency);
        _isAtWork = true;
        try
        {
            if (!_areFilesHere)
            {
                if (isWhole) _files!.Finish();
                else if (!_files!.Ready(time)) return false;
                _areFilesHere = true;
                _reader.Scenes = _files.Scenes;
                if (!isWhole && Stopwatch.GetTimestamp() >= until) return false;
            }
            Func<bool> goOn = _steps.MoveNext;
            while (!_isLetGo && _held.While(_resources, goOn))
            {
                _made = _steps.Current;
                if (!isWhole && Stopwatch.GetTimestamp() >= until) return false;
            }
            if (_isLetGo) return false;
            var roots = new Entity[_reader.Roots.Count];
            for (var at = 0; at < roots.Length; at++) roots[at] = _world.EntityOf(_reader.Roots[at]);
            Roots = roots;
            Finished = true;
            _steps.Dispose();
            _files?.HandTo(_held);
            _world.SceneResources.Take(_held);
            _reader.Show();
            return true;
        }
        catch
        {
            _isLetGo = true;
            throw;
        }
        finally
        {
            _isAtWork = false;
            if (_isLetGo) LetGo();
        }
    }

    /// <summary>Lets go of it before it is finished: nothing it has made is left. Afterwards it does nothing.</summary>
    public void Dispose()
    {
        if (Finished || _isLetGo) return;
        _isLetGo = true;
        // A script made as a part of it may be what lets go: the step it is in ends first.
        if (!_isAtWork) LetGo();
    }

    private void LetGo()
    {
        _steps.Dispose();
        if (!_world.IsDisposed) _reader.LetGoOfAll();
        _files?.LetGo();
        _held.LetGo();
    }
}
