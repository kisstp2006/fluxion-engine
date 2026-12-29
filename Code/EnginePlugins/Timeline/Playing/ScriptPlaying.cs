// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Moves a field of a script along a track's keys: a number, a vector, a rotation and a colour on its way from one key to the next, and all else at once.</summary>
internal sealed class ScriptPlaying : TrackPlaying
{
    /// <summary>A key's value as the field's bytes, or itself where it is no plain data.</summary>
    private readonly record struct Step(byte[] Bytes, object? Thing);

    private readonly GameWorld _world;
    private readonly EntityId _entity;
    private readonly ScriptTrack _track;
    private readonly LaidScriptFields _all;
    /// <summary>The keys on their way to each other; null for a field that goes from one to the next at once.</summary>
    private readonly AnimationTrack? _way;
    /// <summary>Each key's value for such a field.</summary>
    private readonly Step[] _steps;
    private readonly byte[] _value;
    private readonly bool _isWhole;
    /// <summary>What it found last, let go of with what it laid: the game's code may be loaded anew.</summary>
    private ScriptType? _type;
    private ScriptField? _field;
    private LaidField? _laid;
    /// <summary>The key whose thing the script was given last.</summary>
    private int _shown = -1;
    private int _cursor;
    private float _time;

    private ScriptPlaying(ScriptTrack track, TrackBinder binder, ScriptType type, ScriptField field, AnimationTrack? way, Step[] steps)
    {
        (_world, _entity, _track, _type, _field, _way, _steps) = (binder.World, binder.Entity, track, type, field, way, steps);
        _all = binder.World.ModuleOrAdd<LaidScriptFields>();
        _value = new byte[field.Size];
        _isWhole = ScriptValues.IsWhole(field.ValueType);
    }

    public static TrackPlaying? Of(ScriptTrack track, TrackBinder binder)
    {
        if (track.Keys.Count == 0) return binder.Refuse("it has no key");
        if (binder.World.EntityOf(binder.Entity).GetScript(track.Script) is not { } script)
            return KeptPlaying.IsKept(track, binder) ? KeptPlaying.Of(track, binder) : binder.Refuse($"the entity has no script {track.Script}");
        var type = script.ScriptType;
        if (type.Field(track.Field) is not { } field) return binder.Refuse($"{track.Script} has no field {track.Field} that a scene holds");
        if (ScriptValues.KindOf(field.ValueType) is not ValueKind.None and var kind)
        {
            var way = new AnimationTrack("", "");
            return KeyValues.TryRead(track, kind, way, out var wrong) ? new ScriptPlaying(track, binder, type, field, way, []) : binder.Refuse(wrong);
        }
        if (!type.CanCreate) return binder.Refuse($"{track.Script} is no script that a scene can hold");
        try
        {
            return new ScriptPlaying(track, binder, type, field, way: null, ReadSteps(track, binder, type, field));
        }
        catch (SceneException wrong)
        {
            return binder.Refuse($"{track.Script}: {wrong.Message}");
        }
    }

    private static Step[] ReadSteps(ScriptTrack track, TrackBinder binder, ScriptType type, ScriptField field)
    {
        // A new one that is on no entity reads the values as a scene has them.
        var reader = type.Create();
        return binder.ValuesOf(track.Keys, (key, options, held) =>
        {
            held.While(options.Resources, () =>
            {
                SceneParts.Give(reader, KeyValues.Around(field.Name, key.Value), binder.World, options);
                return true;
            });
            var bytes = new byte[field.Size];
            return new Step(bytes, field.TryRead(reader, bytes) ? null : field.GetValue(reader));
        });
    }

    private Script? Script => _world.EntityOf(_entity).GetScript(_track.Script);

    public override bool StillFits => _type is not null && Script?.ScriptType == _type;

    public override void Lay(in TimelineMoment moment)
    {
        if (_field is not { } field || Script is not { } script) return;
        _laid ??= _all.Take(_entity, _track.Script, field);
        _time = moment.Time;
        if (_way is { } way)
        {
            ScriptValues.Write(field.ValueType, way.Sample(moment.Time, ref _cursor), _value);
            _laid.Put(script, field, _value);
            return;
        }
        var at = _track.IndexAt(moment.Time);
        if (field.Size > 0) _laid.Put(script, field, _steps[at].Bytes);
        else if (at != _shown) _laid.Put(script, field, _steps[at].Thing);
        _shown = at;
    }

    /// <summary>Stays between two frames: see <see cref="LaidScriptFields"/>.</summary>
    public override void Lift() { }

    public override void PutBack() => LetGo(givesBack: true);

    public override void Leave() => LetGo(givesBack: false);

    private void LetGo(bool givesBack)
    {
        if (_laid is not { } laid) return;
        _all.LetGo(laid, _entity, _track.Script, _field!.Name, givesBack ? Script : null);
        (_laid, _type, _field, _shown) = (null, null, null, -1);
    }

    public override string? ValueOf(EntityId entity, string part, string field) =>
        _laid is not null && entity == _entity && KeptPlaying.IsOf(_track, part, field) ? KeyValues.TextAt(_track, _way, _time, _isWhole) : null;
}
