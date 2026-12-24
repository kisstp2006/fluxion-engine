// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using GameEntity = Fluxion.Core.World.Entity;

namespace Fluxion.Core.Scenes;

// The scripts of an entity, and the fields each of them saves.
public sealed partial class SceneReader
{
    private bool ReadMigratedScript(EntityId entity, ref Utf8JsonReader json, bool instance)
    {
        if (!World.TryGetModule<SceneScriptSources>(out var sources)) return false;
        if (instance && World.TryGetModule<Scripts>(out var scripts) && scripts.ListOn(entity) is { } inherited)
            foreach (var script in inherited)
                if (script.FromLegacyScene) scripts.Remove(script);

        if (json.TokenType != JsonTokenType.StartObject) return false;
        var source = json;
        if (!Find(ref source, "source"u8) || source.TokenType != JsonTokenType.String ||
            sources.Find(source.GetString()!) is not { } create) return false;

        using var settings = JsonDocument.ParseValue(ref json);
        var saved = settings.RootElement;
        var migrated = create(saved);
        migrated.FromLegacyScene = true;
        if (saved.TryGetProperty(Scene.EnabledKey, out var enabled) && enabled.ValueKind is JsonValueKind.True or JsonValueKind.False)
            migrated.Enabled = enabled.GetBoolean();
        new GameEntity(World, entity).AddScript(migrated);
        // Keep the source path and settings usable by a subsequent load, and by the legacy runtime.
        World.ModuleOrAdd<SceneKept>().Keep(entity, Scene.LegacyScriptKey, saved.GetRawText());
        return true;
    }

    /// <summary>The entity's scripts, each made, given its fields and put on it; on an instance's root, given over
    /// the ones of their type its own scene put there, in order.</summary>
    private void ReadScripts(EntityId entity, ref Utf8JsonReader json, bool instance)
    {
        _component = Scene.ScriptsKey;
        if (json.TokenType != JsonTokenType.StartArray) throw Wrong("", "the scripts on an entity, which are a list");
        var scripts = _scripts ??= World.ModuleOrAdd<Scripts>();
        var on = new GameEntity(World, entity);
        _listed.Clear();
        // On an instance's root, the kept scripts of its own scene this list has gone over.
        var given = instance ? new HashSet<int>() : null;
        for (_item = 0; NextItem(ref json); _item++)
        {
            if (!ListsProblems)
            {
                ReadScript(on, scripts, ref json, given);
                continue;
            }
            var item = json;
            try
            {
                ReadScript(on, scripts, ref json, given);
            }
            catch (Exception wrong)
            {
                AddProblem("", wrong);
                json = item;
                World.ModuleOrAdd<SceneKept>().KeepScript(entity, RawText(ref json), given);
            }
        }
        _item = -1;
        _component = "";
    }

    /// <summary>One script of the list; <paramref name="given"/> on an instance's root.</summary>
    private void ReadScript(GameEntity on, Scripts scripts, ref Utf8JsonReader json, HashSet<int>? given)
    {
        var type = ScriptTypeOf(json);
        if (type is not null) _listed.Add(type);
        if (type is not { CanCreate: true } || _options.WithoutCode)
        {
            if (!_options.WithoutCode) SayUnknown(json);
            World.ModuleOrAdd<SceneKept>().KeepScript(on.Id, RawText(ref json), given);
            return;
        }
        var script = given is not null ? Given(scripts.ListOn(on.Id), type) : null;
        var made = script is null;
        var whole = json;
        try
        {
            script ??= CreateOrSay(type);
        }
        catch (SceneException wrong) when (!ListsProblems)
        {
            SayOnce(on, wrong.Message, "and its text is kept");
            World.ModuleOrAdd<SceneKept>().KeepScript(on.Id, RawText(ref json), given);
            return;
        }
        while (NextField(ref json))
        {
            if (!ListsProblems)
            {
                var start = json.TokenStartIndex;
                try
                {
                    ReadField(ref json, type, script);
                }
                catch (Exception)
                {
                    json = whole;
                    while (NextField(ref json) && json.TokenStartIndex != start) json.Skip();
                    ReadWhatFits(ref json, type, script, on);
                    continue;
                }
                if (HasSeenLinks) KeepLink(on.Id, null, script, start, in json);
                continue;
            }
            var field = json;
            try
            {
                ReadField(ref json, type, script);
            }
            catch (Exception wrong)
            {
                PassOver(ref json, field, wrong);
            }
        }
        if (made) on.AddScript(script);
    }

    /// <summary>Reads a field of a script again, in a game, whose value does not fit: as a tool reads it, so that the fields of a struct
    /// that fit are read, and the rest holds what a new script has. What is wrong is said.</summary>
    private void ReadWhatFits(ref Utf8JsonReader json, ScriptType type, Script script, GameEntity on)
    {
        var problems = new List<SceneProblem>();
        var field = json;
        _seen.Clear();
        _problems = problems;
        try
        {
            ReadField(ref json, type, script);
        }
        catch (Exception wrong)
        {
            PassOver(ref json, field, wrong);
        }
        finally
        {
            (_problems, _nested) = (null, "");
        }
        foreach (var problem in problems) SayOnce(on, $"{(_isInside ? "" : _source + ": ")}{problem.Place}: {problem.Message}", $"and {type.Name} has there what it has without it");
    }

    /// <summary>Says a fault the scene is opened with all the same, once in a world however often the scene is made in it.</summary>
    private void SayOnce(GameEntity on, string wrong, string outcome)
    {
        if (World.ModuleOrAdd<SceneKept>().IsNews(wrong)) Log.Error($"{wrong}, on {on}, {outcome}");
    }

    private void ReadField(ref Utf8JsonReader json, ScriptType type, Script script)
    {
        if (json.ValueTextEquals("type"u8)) json.Skip();
        else if (json.ValueTextEquals("enabled"u8))
        {
            json.Read();
            script.Enabled = Boolean(ref json, Scene.EnabledKey);
        }
        else if (json.ValueTextEquals("pause"u8))
        {
            json.Read();
            script.Pause = (PauseBehavior)Member(ref json, Scene.PauseKey, SceneWriter.PauseNames);
        }
        else if (!type.Read(this, ref json, script)) ReadOther(ref json, type, script);
    }

    /// <summary>A new script, whose constructor is the game's: what it throws is a fault like any other.</summary>
    private Script CreateOrSay(ScriptType type)
    {
        try
        {
            return type.Create();
        }
        catch (Exception thrown)
        {
            var cause = thrown.GetBaseException();
            var reason = $"the constructor of {type.Name} threw {cause.GetType().Name}: {cause.Message}";
            throw new SceneException($"{Where("")}: {reason}") { Place = PlaceOf(""), Reason = reason, Kind = SceneProblemKind.FailedScript };
        }
    }

    /// <summary>Says, once in a scene for each name, that a script of it is kept as it is written but runs nothing: a
    /// misspelt or renamed class is found by it.</summary>
    private void SayUnknown(Utf8JsonReader item)
    {
        Find(ref item, "type"u8);
        var name = item.GetString()!;
        if (ListsProblems) AddProblem(PlaceOf(""), $"no code here has a script \"{name}\", and it is kept as it is written", SceneProblemKind.UnknownScript);
        else if (_unknownScripts.Add(name)) Log.Warning($"{Where("")}: no code here has a script \"{name}\" to put on an entity, and it does nothing");
    }

    /// <summary>The type a script's object says, looked for ahead of its fields: null when no script type has that name.</summary>
    private ScriptType? ScriptTypeOf(Utf8JsonReader item)
    {
        if (item.TokenType != JsonTokenType.StartObject || !Find(ref item, "type"u8) || item.TokenType != JsonTokenType.String)
            throw Wrong("", $"a script, which is an object that says its \"{Scene.ScriptTypeKey}\"");
        if (_scriptTypesAt != ScriptTypes.Changes)
        {
            // The game's code was loaded again while the scene is on its way.
            _scriptTypes.Clear();
            _scriptTypesAt = ScriptTypes.Changes;
        }
        foreach (var (known, name) in _scriptTypes)
            if (item.ValueTextEquals(name)) return known;
        var type = ScriptTypes.Find(item.GetString()!);
        if (type is not null) _scriptTypes.Insert(0, (type, Encoding.UTF8.GetBytes(item.GetString()!)));
        return type;
    }

    /// <summary>The script of <paramref name="type"/> an instance's own scene put on its root that the script being
    /// read is: the n-th of that type for its n-th.</summary>
    private Script? Given(List<Script>? onEntity, ScriptType type)
    {
        if (onEntity is null) return null;
        // The list holds the one being read too.
        var before = -1;
        foreach (var listed in _listed)
            if (listed == type) before++;
        foreach (var script in onEntity)
            if (!script.Stopped && script.ScriptType == type && before-- == 0) return script;
        return null;
    }

    /// <summary>A key a scene gives a script that no field of its type reads: a variable of a script that keeps its
    /// own, else passed over, and said unless its type has a field by that name.</summary>
    private void ReadOther(ref Utf8JsonReader json, ScriptType type, Script script)
    {
        var name = json.GetString()!;
        json.Read();
        if (type.Field(name) is null)
        {
            var own = script as IScriptVariables;
            if (own?.ReadVariable(this, name, ref json) == true) return;
            var wrong = $"{type.Name} has no field {(own is null ? "" : "or variable ")}\"{name}\", and the value given it is passed over";
            if (ListsProblems) AddProblem(PlaceOf(name), wrong, SceneProblemKind.UnknownField);
            else Log.Warning($"{Where(name)}: {wrong}");
        }
        json.Skip();
    }
}
