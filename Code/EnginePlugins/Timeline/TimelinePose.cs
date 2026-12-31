// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Text.Json;
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Application;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline;

/// <summary>
/// Shows a time of a timeline, or of a clip, in a world that stands still, as an editor does while someone moves along it: as the game would show it, but
/// that no sound starts, no mark is said and nothing is made. What it showed before is given back first, to the byte, so one time looks the same however it
/// was come to, and <see cref="PutBack"/> leaves the world as it was found.
/// <code>
/// using var pose = new TimelinePose(application, world);
/// pose.Show(timeline, door, 1.5f);      // from a file, or made this moment and never saved
/// world.Look();                          // and draw
/// pose.PutBack();                        // before the world is changed or read, by its text or otherwise
/// </code>
/// A timeline that shares tracks with the one shown before keeps what was found for those, so one that is changed again and again is shown quickly.
/// </summary>
public sealed partial class TimelinePose(GameApplication application, GameWorld world) : IDisposable
{
    /// <summary>What a scene's path of a script's field begins with: <c>scripts/Door/speed</c>.</summary>
    internal const string Scripts = "scripts/";

    private readonly Dictionary<EntityId, MorphWeights3D> _morphs = [];
    /// <summary>Each entity's components as they are shown, once one of its fields was asked for.</summary>
    private readonly Dictionary<EntityId, JsonElement> _shown = [];
    private TimelineStage? _stage;
    private TimelineBinding? _timeline;
    private ClipPose? _clip;
    /// <summary>What blocks play in place of the files that they name, by those names, and the libraries that such a clip is of.</summary>
    private readonly Dictionary<string, object> _instead = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Handle<AnimationLibrary>> _libraries = new(StringComparer.Ordinal);

    /// <summary>Whether a time is shown now.</summary>
    public bool IsShown { get; private set; }

    /// <summary>The time that is shown, in seconds.</summary>
    public float Time { get; private set; }

    /// <summary>Why a track moves nothing, by its id, or for a clip by its place among the clip's tracks, <c>3</c>: as of what was last shown.</summary>
    public IReadOnlyDictionary<string, string> Problems { get; private set; } = new Dictionary<string, string>();

    /// <summary>Has blocks play a timeline in place of the file that they name, as one that someone works on and has not saved: from the next
    /// <see cref="Show(Timeline, EntityId, float)"/> on.</summary>
    /// <param name="name">As the blocks name the file, <c>uid://…</c>.</param>
    public void PlayInstead(string name, Timeline timeline) => _instead[name] = timeline;

    /// <summary>The same for one clip of a library, whose others stay as they are in the file.</summary>
    public void PlayInstead(string name, AnimationClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (_instead.GetValueOrDefault(name) is AnimationLibrary known && known.Clips.Contains(clip)) return;
        if (!_libraries.TryGetValue(name, out var handle)) _libraries[name] = handle = application.Resources.Load<AnimationLibrary>(name);
        var library = new AnimationLibrary(name);
        if (application.Resources.TryGet(handle, out var file))
        {
            library.Clips.AddRange(file.Clips.Where(other => other.Name != clip.Name));
            library.BlendSpaces.AddRange(file.BlendSpaces);
            library.Masks.AddRange(file.Masks);
        }
        library.Clips.Add(clip);
        _instead[name] = library;
    }

    /// <summary>Has all blocks play what stands in their files again.</summary>
    public void PlayFiles() => _instead.Clear();

    /// <summary>The same as <see cref="Problems"/> of a timeline or a clip that is played by a block of the one that is shown, however deep, as one given by <see cref="PlayInstead(string, Timeline)"/>.</summary>
    public IReadOnlyDictionary<string, string> ProblemsIn(object played) => _timeline?.ProblemsIn(played)?.ToDictionary() ?? [];

    /// <summary>Shows a timeline as it is <paramref name="time"/> seconds in.</summary>
    /// <param name="player">Whose timeline it is: its roles are found from there, and it gives those that its <see cref="TimelinePlayer"/> gives. None for a
    /// timeline that nothing here plays: its roles are found by their ids in the world.</param>
    public void Show(Timeline timeline, EntityId player, float time)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        PutBack();
        var stage = StageOf(player);
        ref var given = ref world.Entities.FindEvenDisabled<TimelinePlayer>(player);
        stage.Give(Unsafe.IsNullRef(ref given) ? default : given.Roles, more: null);
        stage.Look(now: 0);
        _clip = null;
        _timeline ??= new TimelineBinding(stage, timeline);
        _timeline.Take(timeline);
        _timeline.Fit();
        Time = Math.Clamp(time, 0, timeline.Length);
        _timeline.Lay(new TimelineMoment(Time, Speed: 0, Leapt: true));
        Timelines.Settle(world);
        Problems = _timeline.Problems().ToDictionary();
        Shown(stage);
    }

    /// <summary>Shows a clip as it is <paramref name="time"/> seconds in, on an entity and all under it, with no player.</summary>
    public void Show(AnimationClip clip, EntityId root, float time)
    {
        ArgumentNullException.ThrowIfNull(clip);
        PutBack();
        var stage = StageOf(root);
        stage.Look(now: 0);
        _timeline = null;
        // Bound each time: a clip has no way to tell that it was changed, and this is what a tool changes.
        _clip = new ClipPose(stage, clip, root);
        Time = Math.Clamp(time, 0, clip.Length);
        _clip.Lay(Time);
        Problems = _clip.Problems;
        Shown(stage);
    }

    /// <summary>Gives back all that <see cref="Show(Timeline, EntityId, float)"/> found, to the byte.</summary>
    public void PutBack()
    {
        if (!IsShown) return;
        IsShown = false;
        _shown.Clear();
        foreach (var (entity, weights) in _morphs)
        {
            ref var now = ref world.Entities.FindEvenDisabled<MorphWeights3D>(entity);
            if (!Unsafe.IsNullRef(ref now)) now = weights;
        }
        _morphs.Clear();
        LiftAll();
        _timeline?.PutBack();
    }

    private void LiftAll()
    {
        Timelines.LiftLast(world);
        _clip?.Lift();
        _timeline?.Lift();
    }

    /// <summary>What a field is as it is shown now, in full, as the JSON that a scene would have for it; null for one that the timeline leaves alone, and while
    /// nothing is shown.</summary>
    /// <param name="path">The component's name and the field's as a scene has them, <c>Transform3D/position</c> or <c>Transform3D/position/x</c>; a script's by its
    /// type, <c>scripts/Door/speed</c>; or <c>enabled</c>, the entity's own.</param>
    public string? ValueOf(EntityId entity, string path)
    {
        if (!IsShown) return null;
        var isScript = path.StartsWith(Scripts, StringComparison.Ordinal);
        var cut = path.IndexOf('/', isScript ? Scripts.Length : 0);
        var (part, field) = cut < 0 ? ("", path) : (path[..cut], path[(cut + 1)..].Replace('/', '.'));
        var value = _timeline?.ValueOf(entity, part, field) ?? _clip?.ValueOf(entity, part, field);
        return value is not "" ? value : isScript ? null : FieldOf(entity, part, field);
    }

    private string? FieldOf(EntityId entity, string component, string field)
    {
        if (!_shown.TryGetValue(entity, out var found))
        {
            using var document = JsonDocument.Parse(SceneParts.All(world.EntityOf(entity), new SceneSaveOptions { Indent = 0, Resources = application.Resources }));
            _shown[entity] = found = document.RootElement.Clone();
        }
        if (!found.TryGetProperty(component, out found)) return null;
        foreach (var name in field.Split('.'))
            if (found.ValueKind != JsonValueKind.Object || !found.TryGetProperty(name, out found)) return null;
        return found.GetRawText();
    }

    private TimelineStage StageOf(EntityId player)
    {
        if (_stage is { } held && held.Player == player) return held;
        _stage?.Assets.LetGo();
        _timeline = null;
        return _stage = new TimelineStage(application, world, player, say: null, _instead);
    }

    private void Shown(TimelineStage stage)
    {
        IsShown = true;
        Express(stage.Rig);
    }

    /// <summary>Draws the expressions that were laid into the morphs that make them: in a world that runs, the avatars do so themselves.</summary>
    private void Express(AnimationRig rig)
    {
        Span<float> room = stackalloc float[ExpressionSet.PresetCount + Expressions3D.MaxCustom];
        for (var slot = 0; slot < rig.SlotCount; slot++)
        {
            ref readonly var target = ref rig.SlotAt(slot);
            if (target is not { Kind: SlotKind.Expression, Expressions: { } set }) continue;
            ref var weights = ref world.Entities.Find<Expressions3D>(target.Entity);
            if (Unsafe.IsNullRef(ref weights)) continue;
            foreach (var expression in set.Expressions)
                foreach (var bind in expression.Morphs)
                    if (world.Tree.FindPath(target.Entity, bind.Path) is { IsNone: false } entity && world.EntityOf(entity).TryGet<MorphWeights3D>(out var morphs)) _morphs.TryAdd(entity, morphs.Value);
            world.ModuleOrAdd<AvatarWorld>().Apply(target.Entity, set, weights, room);
        }
    }

    /// <summary>Puts the world back, and lets go of the files that were read for it.</summary>
    public void Dispose()
    {
        PutBack();
        _stage?.Assets.LetGo();
        (_stage, _timeline, _clip) = (null, null, null);
        foreach (var library in _libraries.Values) application.Resources.Release(library);
        _libraries.Clear();
    }
}
