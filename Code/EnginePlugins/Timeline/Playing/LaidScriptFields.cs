// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>What the timelines of a world have in the fields of its scripts, and what the scripts had there themselves. A script's setter is the game's code: it is called
/// only for a value that the field does not have, and not each frame to take one off and to lay the next, as a component's field is. So all timelines that move one field
/// share what is under them, each asks for its value, and the last one's is given once all were laid (<see cref="Settle"/>). It holds no script from frame to frame, as its
/// code may be loaded anew at any time.</summary>
internal sealed class LaidScriptFields : WorldModule
{
    private readonly record struct Place(EntityId Entity, string Script, string Field);

    private readonly Dictionary<Place, LaidField> _fields = [];

    protected override void Initialize() { }

    /// <summary>One more that moves a field: <see cref="LetGo"/> of it.</summary>
    public LaidField Take(EntityId entity, string script, ScriptField field)
    {
        var place = new Place(entity, script, field.Name);
        if (!_fields.TryGetValue(place, out var held) || held.Size != field.Size) _fields[place] = held = new LaidField(field.Size);
        held.Users++;
        return held;
    }

    /// <summary>Gives each field what was asked for it last.</summary>
    public void Settle()
    {
        foreach (var (place, field) in _fields) Try(place, field, static field => field.Settle());
    }

    /// <summary>One less: the last gives back what the script had.</summary>
    /// <param name="on">The script; null for one that is gone.</param>
    /// <param name="kept">What stays in the field as the script's own; null where it is given back.</param>
    public void LetGo(LaidField field, EntityId entity, string script, string name, Script? on, ScriptValue? kept)
    {
        var place = new Place(entity, script, name);
        if (kept is not null) Try(place, field, laid => laid.Keep(kept));
        if (--field.Users > 0) return;
        _fields.Remove(place);
        if (kept is null && on?.ScriptType.Field(name) is { } there) Try(place, field, laid => laid.GiveBack(on, there));
    }

    /// <summary>A setter that throws is told of, and its field left alone: the rest goes on.</summary>
    private void Try(in Place place, LaidField field, Action<LaidField> work)
    {
        if (field.IsRefused) return;
        try
        {
            work(field);
        }
        catch (Exception wrong)
        {
            field.IsRefused = true;
            Log.Warning($"{place.Script}.{place.Field} does not accept the value of the timeline and stays unchanged: {wrong.Message}", World.EntityOf(place.Entity));
        }
    }
}

/// <summary>What a script's field is to have: its bytes, or the thing itself where it is no plain data.</summary>
internal sealed class ScriptValue(byte[] bytes, object? thing)
{
    public byte[] Bytes { get; } = bytes;
    public object? Thing { get; } = thing;
}

/// <summary>What timelines have in one field.</summary>
internal sealed class LaidField(int size)
{
    /// <summary>What the script had, what was asked of it last, what it made of that, and room to look at what it has now.</summary>
    private readonly byte[] _own = new byte[size], _asked = new byte[size], _laid = new byte[size], _now = new byte[size];
    private object? _ownThing, _laidThing;
    private bool _isLaid;
    /// <summary>What was asked for since the last time that it was settled; no script where nothing was.</summary>
    private Script? _script;
    private ScriptField? _field;
    private ScriptValue? _wanted;
    /// <summary>The thing that the script was given last: it is given once, and what the script makes of the field then stays until the next.</summary>
    private ScriptValue? _given;

    public int Size => size;
    public int Users { get; set; }

    /// <summary>Whether the script threw as it was given a value.</summary>
    public bool IsRefused { get; set; }

    /// <summary>Wants the script's field to have a value: the last to ask gets it.</summary>
    public void Ask(Script script, ScriptField field, ScriptValue value) => (_script, _field, _wanted) = (script, field, value);

    /// <summary>What the field would have without the next that asks for a value: what was asked for it before, or else the script's own. False where it cannot be read.</summary>
    public bool TryReadUnder(Script script, ScriptField field, Span<byte> into)
    {
        if (_script is not null) return _wanted!.Bytes.AsSpan().TryCopyTo(into);
        if (!field.TryRead(script, _now)) return false;
        (_isLaid && _now.AsSpan().SequenceEqual(_laid) ? _own : _now).CopyTo(into);
        return true;
    }

    public void Settle()
    {
        if (_script is not { } script) return;
        _script = null;
        if (size > 0) Put(script, _field!, _wanted!.Bytes);
        else if (_wanted != _given) Put(script, _field!, _wanted!.Thing);
        _given = _wanted;
    }

    /// <summary>Has a value be the script's own from now on, also for those that still lie over it.</summary>
    public void Keep(ScriptValue value)
    {
        Settle();
        value.Bytes.CopyTo(_own, 0);
        _ownThing = value.Thing;
    }

    /// <summary>Gives the script's field a value, if it does not have it. What the script has written there since the last time is its own from now on.</summary>
    private void Put(Script script, ScriptField field, ReadOnlySpan<byte> value)
    {
        if (!field.TryRead(script, _now)) return;
        var isUntouched = _isLaid && _now.AsSpan().SequenceEqual(_laid);
        if (!isUntouched) _now.CopyTo(_own, 0);
        else if (value.SequenceEqual(_asked)) return;
        value.CopyTo(_asked);
        _isLaid = true;
        if (!value.SequenceEqual(_now)) field.TryWrite(script, value);
        field.TryRead(script, _laid);
    }

    /// <summary>The same for a value that is no plain data, as a text.</summary>
    private void Put(Script script, ScriptField field, object? value)
    {
        var now = field.GetValue(script);
        if (!_isLaid || !Equals(now, _laidThing)) _ownThing = now;
        _isLaid = true;
        if (!Equals(now, value)) field.SetValue(script, value);
        _laidThing = field.GetValue(script);
    }

    /// <summary>Gives the script what it had, unless it has written there since.</summary>
    public void GiveBack(Script script, ScriptField field)
    {
        if (!_isLaid || field.Size != size) return;
        if (size == 0)
        {
            if (Equals(field.GetValue(script), _laidThing)) field.SetValue(script, _ownThing);
        }
        else if (field.TryRead(script, _now) && _now.AsSpan().SequenceEqual(_laid) && !_now.AsSpan().SequenceEqual(_own)) field.TryWrite(script, _own);
    }
}
