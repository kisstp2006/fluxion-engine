// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>What the timelines of a world have in the fields of its scripts, and what the scripts had there themselves. A script's setter is the game's code: it is called
/// only for a value that the field does not have, and not each frame to take one off and to lay the next, as a component's field is. So all timelines that move one field
/// share what is under them. It holds no script, whose code may be loaded anew at any time.</summary>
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

    /// <summary>One less: the last gives back what the script had.</summary>
    /// <param name="on">The script; null for one that is gone, or that keeps what it has now.</param>
    public void LetGo(LaidField field, EntityId entity, string script, string name, Script? on)
    {
        if (--field.Users > 0) return;
        _fields.Remove(new Place(entity, script, name));
        if (on?.ScriptType.Field(name) is { } there) field.GiveBack(on, there);
    }
}

/// <summary>What timelines have in one field.</summary>
internal sealed class LaidField(int size)
{
    /// <summary>What the script had, what was asked of it last, what it made of that, and room to look at what it has now.</summary>
    private readonly byte[] _own = new byte[size], _asked = new byte[size], _laid = new byte[size], _now = new byte[size];
    private object? _ownThing, _laidThing;
    private bool _isLaid;

    public int Size => size;
    public int Users { get; set; }

    /// <summary>Gives the script's field a value, if it does not have it. What the script has written there since the last time is its own from now on.</summary>
    public void Put(Script script, ScriptField field, ReadOnlySpan<byte> value)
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
    public void Put(Script script, ScriptField field, object? value)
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
