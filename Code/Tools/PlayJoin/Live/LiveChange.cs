// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Live;

/// <summary>A change of a thing of the running world at a path of it, as an editor changes a scene's text: <c>name</c>, <c>PointLight3D</c>,
/// <c>PointLight3D/color/r</c>, <c>scripts/0/Health</c>, or by its type <c>scripts/Game.Door#2/Health</c>; the empty path is the thing itself.
/// Nothing in place of a value takes away what is there: a part goes, and a field has the code's own value again.</summary>
internal sealed class LiveChange(Entity thing, string path, SceneLoadOptions options, EntityWatch watch)
{
    private const string Name = "name", Enabled = "enabled", Groups = "groups", Scripts = "scripts", ScriptType = "type";
    private const char NumberMark = '#';

    private readonly string[] _keys = path.Length == 0 ? [] : path.Split(LiveWire.Within);

    private JsonNode Whole() => JsonNode.Parse(watch.All(thing))!;

    /// <summary>The JSON that is there now; null for nothing.</summary>
    public string? Now()
    {
        if (!thing.IsAlive) return null;
        JsonNode? found = Whole();
        if (_keys is [Scripts, var which, ..])
        {
            var place = PlaceOf(which);
            found = place < 0 ? null : found?[Scripts]?[place];
            return Below(found, _keys.AsSpan(2))?.ToJsonString();
        }
        // Being on is what a scene does not say.
        if (_keys is [Enabled]) return found?[Enabled]?.ToJsonString() ?? "true";
        if (_keys is [_, Enabled] && found?[_keys[0]] is JsonObject part && !part.ContainsKey(Enabled)) return "true";
        return Below(found, _keys)?.ToJsonString();
    }

    private static JsonNode? Below(JsonNode? found, ReadOnlySpan<string> keys)
    {
        foreach (var key in keys)
            found = found switch
            {
                JsonObject members => members[key],
                JsonArray items when int.TryParse(key, out var at) && at >= 0 && at < items.Count => items[at],
                _ => null,
            };
        return found;
    }

    /// <param name="json">The value; null to take away what is there.</param>
    public void Do(string? json)
    {
        var value = json is null ? null : JsonNode.Parse(json);
        switch (_keys)
        {
            case []:
                if (json is not null) throw new NotSupportedException("a thing that runs is not given another whole: change what it has");
                thing.Despawn();
                return;
            case [Name]: thing.Name = value?.GetValue<string>(); return;
            case [Enabled]: thing.Enabled = value?.GetValue<bool>() ?? true; return;
            case [Groups]:
                foreach (var group in thing.World.Tree.GroupsOf(thing.Id).ToArray()) thing.Groups.Remove(group);
                foreach (var group in value as JsonArray ?? []) thing.Groups.Add(group!.GetValue<string>());
                return;
            case [Scripts]:
                if (json is not null) throw new NotSupportedException("the scripts of a thing that runs are changed one by one");
                foreach (var each in thing.Scripts.ToArray()) each.Remove();
                return;
            case [Scripts, var which, .. var field]: DoToScript(which, field, value, json is not null); return;
            case [var part, .. var field]: DoToPart(part, field, value, json is not null); return;
        }
    }

    // ---- Components

    private void DoToPart(string part, string[] field, JsonNode? value, bool isGiven)
    {
        if (field.Length == 0)
        {
            if (!isGiven)
            {
                SceneParts.Remove(thing, part);
                return;
            }
            // What it does not say of the part has the code's own value.
            if (SceneParts.Has(thing, part)) Give(part, Over(SceneParts.Defaults(part), value));
            else SceneParts.Set(thing, part, value!.ToJsonString(), options);
            if (value![Enabled] is null) SceneParts.SetEnabled(thing, part, true);
            return;
        }
        if (!SceneParts.Has(thing, part)) throw new KeyNotFoundException($"it has no {part}");
        if (field is [Enabled] && !HasField(part, Enabled))
        {
            SceneParts.SetEnabled(thing, part, value?.GetValue<bool>() ?? true);
            return;
        }
        Give(part, Changed(Whole()[part]!, JsonNode.Parse(SceneParts.Defaults(part))!, field, value, isGiven));
    }

    /// <summary>Gives the component fields. One that is to have a number no JSON can say, as an infinite one, has it from the code: the component is then made anew.</summary>
    private void Give(string part, JsonNode fields)
    {
        var now = Whole()[part]!;
        DropNothing(fields, now);
        try
        {
            SceneParts.Set(thing, part, fields.ToJsonString(), options);
        }
        catch (SceneException) when (fields.AsObject().Any(HasNothing))
        {
            var whole = Over(now.ToJsonString(), fields);
            DropNothing(whole, null);
            SceneParts.Remove(thing, part);
            try
            {
                SceneParts.Set(thing, part, whole.ToJsonString(), options);
            }
            catch
            {
                SceneParts.Set(thing, part, now.ToJsonString(), options);
                throw;
            }
        }
    }

    private static bool HasNothing(KeyValuePair<string, JsonNode?> field) => field.Value is null || field.Value is JsonObject members && members.Any(HasNothing);

    /// <summary>Takes out what is to be nothing and is nothing already.</summary>
    private static void DropNothing(JsonNode fields, JsonNode? now)
    {
        foreach (var (key, value) in fields.AsObject().ToList())
            if (value is null && now?[key] is null) fields.AsObject().Remove(key);
            else if (value is JsonObject) DropNothing(value, now?[key] as JsonObject);
    }

    private static bool HasField(string part, string field) => SceneComponents.Find(part)?.Fields.Any(each => each.Name == field) == true;

    /// <summary>The object that gives the outermost field of the path, with the value in its place within it: the other parts of a field stay.</summary>
    /// <param name="standard">Every field as the code has it, for what is not written and what is put back.</param>
    private static JsonObject Changed(JsonNode now, JsonNode standard, string[] field, JsonNode? value, bool isGiven)
    {
        // A reader passes over a field it does not know, as one of an older scene.
        if (!now.AsObject().ContainsKey(field[0]) && !standard.AsObject().ContainsKey(field[0])) throw new KeyNotFoundException($"there is no {field[0]}");
        if (field.Length == 1) return new() { [field[0]] = isGiven ? value : standard[field[0]]?.DeepClone() };
        var whole = Over(standard[field[0]]?.ToJsonString() ?? "{}", now[field[0]]);
        var around = Below(whole, field.AsSpan(1..^1)) ?? throw new KeyNotFoundException($"there is no {string.Join(LiveWire.Within, field)}");
        var wanted = isGiven ? value : Below(standard, field)?.DeepClone();
        if (around is JsonArray items && int.TryParse(field[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var at))
        {
            if (at > items.Count) throw new KeyNotFoundException($"the list has only {items.Count}");
            if (at == items.Count) items.Add(wanted);
            else if (isGiven) items[at] = wanted;
            else items.RemoveAt(at);
        }
        else if (isGiven || wanted is not null) around[field[^1]] = wanted;
        else around.AsObject().Remove(field[^1]);
        return new() { [field[0]] = whole };
    }

    /// <summary>An object's members laid over those of another; any other value in place of it.</summary>
    private static JsonNode Over(string under, JsonNode? over)
    {
        var whole = JsonNode.Parse(under)!;
        if (over is not JsonObject members || whole is not JsonObject below) return over?.DeepClone() ?? whole;
        foreach (var (key, value) in members) below[key] = value?.DeepClone();
        return below;
    }

    // ---- Scripts

    /// <summary>Which of the scripts is called so, by its place or by its type; -1 for none.</summary>
    private int PlaceOf(string which)
    {
        var scripts = Live();
        if (int.TryParse(which, NumberStyles.None, CultureInfo.InvariantCulture, out var place)) return place < scripts.Count ? place : -1;
        var (type, nth) = TypeIn(which);
        for (var at = 0; at < scripts.Count; at++)
            if (scripts[at].ScriptType.Name == type && nth-- == 0) return at;
        return -1;
    }

    private static (string Type, int Nth) TypeIn(string which) =>
        which.LastIndexOf(NumberMark) is > 0 and var mark && int.TryParse(which.AsSpan(mark + 1), out var number) && number > 0 ? (which[..mark], number - 1) : (which, 0);

    /// <summary>Those a scene would be written with, in their order: one that was taken off stays in the engine's list to the end of the frame.</summary>
    private List<Script> Live() => [.. thing.Scripts.Where(script => script.IsAttached)];

    private void DoToScript(string which, string[] field, JsonNode? value, bool isGiven)
    {
        var place = PlaceOf(which);
        if (field.Length > 0)
        {
            if (place < 0) throw new KeyNotFoundException($"it has no script {which}");
            var (script, before) = (Live()[place], Whole()[Scripts]![place]!);
            Give(script, Changed(before, Standard(script.ScriptType, script), field, value, isGiven), before);
            return;
        }
        if (!isGiven)
        {
            if (place >= 0) Live()[place].Remove();
            return;
        }
        var name = value?[ScriptType]?.GetValue<string>() ?? (place >= 0 ? Live()[place].ScriptType.Name : TypeIn(which).Type);
        var type = ScriptTypes.Find(name) ?? throw new KeyNotFoundException($"the running game has no script {name}: it is of code that is newer than the game");
        var given = value as JsonObject ?? [];
        given.Remove(ScriptType);
        // One of another type takes its place; of the same it goes on, with what the value does not say as the code has it.
        var now = place >= 0 && Live()[place].ScriptType == type ? Live()[place] : null;
        if (now is not null)
        {
            Give(now, Over(Standard(type, now).ToJsonString(), given), Whole()[Scripts]![place]!);
            return;
        }
        now = type.Create();
        SceneParts.Give(now, given.ToJsonString(), thing.World, options);
        if (place >= 0) Live()[place].Remove();
        thing.AddScript(now);
    }

    private void Give(Script script, JsonNode fields, JsonNode before)
    {
        DropNothing(fields, before);
        SceneParts.Give(script, fields.ToJsonString(), thing.World, options);
    }

    /// <summary>What a new script of the type holds; of one that nothing can make by its type, only what every script has is known.</summary>
    /// <param name="like">One that is there, whose own keys, as a graph's variables, a new one like it would have too.</param>
    private JsonNode Standard(ScriptType type, Script? like)
    {
        var all = type.CanCreate ? JsonNode.Parse(SceneParts.AllOf(type.Create(), thing.World))! : new JsonObject();
        if (like is not null)
            foreach (var (key, value) in JsonNode.Parse(SceneParts.DefaultVariables(like, thing.World))!.AsObject()) all[key] = value?.DeepClone();
        all[Enabled] = true;
        all["pause"] = "pausable";
        return all;
    }
}
