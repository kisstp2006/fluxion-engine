// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Moves a field of a script along a track's keys: a number, a vector, a rotation and a colour on its way from one key to the next, and all else at once.</summary>
internal sealed class ScriptPlaying : TrackPlaying
{
    /// <summary>A key's value, and what it holds.</summary>
    private readonly record struct Step(ScriptValue Value, HeldResources Held);

    private readonly TimelineStage _stage;
    private readonly EntityId _entity;
    private readonly ScriptTrack _track;
    private readonly LaidScriptFields _all;
    /// <summary>What the track says; null for a field that goes from one value to the next at once.</summary>
    private readonly TrackSource? _source;
    /// <summary>Each key's value for such a field.</summary>
    private readonly Step[] _steps;
    /// <summary>Where such a field is on its way.</summary>
    private readonly ScriptValue _value;
    private readonly ValueKind _kind;
    /// <summary>What it found last, let go of with what it laid: the game's code may be loaded anew.</summary>
    private ScriptType? _type;
    private ScriptField? _field;
    private LaidField? _laid;
    private float _time;

    private ScriptPlaying(ScriptTrack track, TrackBinder binder, ScriptType type, ScriptField field, TrackSource? source, Step[] steps)
    {
        (_stage, _entity, _track, _type, _field, _source, _steps) = (binder.Timeline.Stage, binder.Entity, track, type, field, source, steps);
        _all = binder.World.ModuleOrAdd<LaidScriptFields>();
        _value = new ScriptValue(new byte[field.Size], null);
        _kind = ScriptValues.KindOf(field.ValueType);
    }

    public static TrackPlaying? Of(ScriptTrack track, TrackBinder binder)
    {
        if (binder.World.EntityOf(binder.Entity).GetScript(track.Script) is not { } script)
            return KeptPlaying.IsKept(track, binder) ? KeptPlaying.Of(track, binder) : binder.Refuse($"the entity has no script '{track.Script}'");
        var type = script.ScriptType;
        if (type.Field(track.Field) is not { } field) return binder.Refuse($"{track.Script} has no field '{track.Field}' that is saved in scenes");
        if (ScriptValues.KindOf(field.ValueType) is not ValueKind.None and var kind)
            return TrackSource.Of(track, kind, out var wrong) is { } source ? new ScriptPlaying(track, binder, type, field, source, []) : binder.Refuse(wrong);
        if (TrackSource.WhyNoSteps(track) is { } none) return binder.Refuse(none);
        if (!type.CanCreate) return binder.Refuse($"{track.Script} cannot be created by a scene");
        try
        {
            return new ScriptPlaying(track, binder, type, field, source: null, ReadSteps(track, binder, type, field));
        }
        catch (SceneException fault)
        {
            return binder.Refuse($"{track.Script}: {fault.Message}");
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
            return new Step(new ScriptValue(bytes, field.TryRead(reader, bytes) ? null : field.GetValue(reader)), held);
        });
    }

    private Script? Script => _stage.World.EntityOf(_entity).GetScript(_track.Script);

    public override bool StillFits => _type is not null && Script?.ScriptType == _type;

    public override bool CanMove(IReadOnlySet<EntityId> things, bool hasBones) => false;

    public override void Lay(in TimelineMoment moment)
    {
        if (_field is not { } field || Script is not { } script) return;
        _laid ??= _all.Take(_entity, _track.Script, field);
        _time = moment.Time;
        if (_source is { } source)
        {
            var value = source.At(moment.Time);
            if (_track.Over != TrackOver.Set)
            {
                if (!_laid.TryReadUnder(script, field, _value.Bytes)) return;
                value = ValueOver.Of(ScriptValues.Read(field.ValueType, _kind, _value.Bytes), value, _track.Over);
            }
            ScriptValues.Write(field.ValueType, value, _value.Bytes);
            _laid.Ask(script, field, _value);
        }
        else _laid.Ask(script, field, _steps[_track.IndexAt(moment.Time)].Value);
    }

    /// <summary>Stays between two frames: see <see cref="LaidScriptFields"/>.</summary>
    public override void Lift() { }

    public override void PutBack() => LetGo(kept: null);

    public override void Leave()
    {
        if (_laid is null) return;
        if (_source is not null)
        {
            LetGo(_value);
            return;
        }
        var step = _steps[_track.IndexAt(_time)];
        _stage.Leave(_entity, $"{_track.Script}.{_track.Field}", step.Held);
        LetGo(step.Value);
    }

    private void LetGo(ScriptValue? kept)
    {
        if (_laid is not { } laid) return;
        _all.LetGo(laid, _entity, _track.Script, _field!.Name, Script, kept);
        (_laid, _type, _field) = (null, null, null);
    }

    public override string? ValueOf(EntityId entity, string part, string field)
    {
        if (_laid is null || entity != _entity || !KeptPlaying.IsOf(_track, part, field)) return null;
        var key = _track.Keys.Count > 0 ? _track.Keys[_track.IndexAt(_time)].Value : KeyValues.None;
        return _source is null || KeyValues.IsAsKeyed(_track) ? key : KeyValues.TextOf(ScriptValues.Read(_field!.ValueType, _kind, _value.Bytes), key);
    }
}
