// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SceneText;

/// <summary>The steps of one scene, to take back and to do again.</summary>
public sealed class SceneHistory
{
    private const long Megabyte = 1024 * 1024;

    private readonly SceneFile _file;
    private readonly List<SceneStep> _undo = [], _redo = [];
    private long _mostBytes = 256 * Megabyte;

    internal SceneHistory(SceneFile file) => _file = file;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    /// <summary>The name of the step that is taken back next.</summary>
    public string? NextUndo => _undo.LastOrDefault()?.Name;
    public string? NextRedo => _redo.LastOrDefault()?.Name;
    /// <summary>What stands for the edits of the two (<see cref="SceneStep.Edit"/>): two steps of one name are told apart by it.</summary>
    public object? EditToUndo => _undo.LastOrDefault()?.Edit;
    public object? EditToRedo => _redo.LastOrDefault()?.Edit;
    /// <summary>The steps that can be taken back, the oldest first.</summary>
    public IReadOnlyList<SceneStep> Done => _undo;
    /// <summary>Those that can be done again, the next one first.</summary>
    public IEnumerable<SceneStep> Undone => Enumerable.Reverse(_redo);
    /// <summary>About how much memory the steps take.</summary>
    public long HeldBytes { get; private set; }

    /// <summary>When the steps take more than this, the oldest go. The newest one always stays.</summary>
    public long MostBytes
    {
        get => _mostBytes;
        set
        {
            _mostBytes = value;
            DropOldest();
        }
    }

    /// <summary>Takes back the newest step, and gives what that did; null when there is none.</summary>
    public SceneStep? Undo() => Turn(_undo, SceneStepKind.Undo);

    public SceneStep? Redo() => Turn(_redo, SceneStepKind.Redo);

    private SceneStep? Turn(List<SceneStep> steps, SceneStepKind kind)
    {
        _file.ThrowIfEditing();
        if (steps.Count == 0) return null;
        var turned = steps[^1].Reversed(kind);
        _file.Do(turned);
        return turned;
    }

    /// <summary>Keeps a step just done. An undo or a redo may be of a step this history has not: a journal begun after
    /// that step has only the undo.</summary>
    internal void Note(SceneStep step)
    {
        if (step.Kind == SceneStepKind.Edit)
        {
            HeldBytes -= _redo.Sum(each => each.HeldBytes);
            _redo.Clear();
            Push(_undo, step);
        }
        else
        {
            var (from, to) = step.Kind == SceneStepKind.Undo ? (_undo, _redo) : (_redo, _undo);
            if (from.Count > 0)
            {
                HeldBytes -= from[^1].HeldBytes;
                from.RemoveAt(from.Count - 1);
            }
            Push(to, step);
        }
        DropOldest();
    }

    private void Push(List<SceneStep> steps, SceneStep step)
    {
        steps.Add(step);
        HeldBytes += step.HeldBytes;
    }

    private void DropOldest()
    {
        var dropped = 0;
        for (; HeldBytes > _mostBytes && dropped < _undo.Count - 1; dropped++) HeldBytes -= _undo[dropped].HeldBytes;
        _undo.RemoveRange(0, dropped);
    }
}
