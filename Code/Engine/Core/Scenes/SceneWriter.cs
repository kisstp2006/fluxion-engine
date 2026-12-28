// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using GameEntity = Fluxion.Core.World.Entity;

namespace Fluxion.Core.Scenes;

/// <summary>Writes one scene: what the generated code of each component writes its fields with. Entities go parents
/// first, each family in its order; every entity written, and every one a component points at, is given a UUID.</summary>
public sealed partial class SceneWriter
{
    /// <summary>How <see cref="PauseBehavior"/>'s members are written.</summary>
    internal static readonly string[] PauseNames = ["pausable", "when_paused", "always"];
    private static readonly JsonEncodedText ScriptsKey = JsonEncodedText.Encode(Scene.ScriptsKey);
    private static readonly JsonEncodedText ScriptTypeKey = JsonEncodedText.Encode(Scene.ScriptTypeKey);
    private static readonly JsonEncodedText EnabledKey = JsonEncodedText.Encode(Scene.EnabledKey);

    private readonly SceneSaveOptions _options;
    private readonly Dictionary<ushort, (SceneComponent? Component, bool Disabled)> _byId = [];
    private readonly List<(SceneComponent Component, bool Disabled)> _written = [];
    /// <summary>The script types this save met that no scene can make, each said once.</summary>
    private readonly HashSet<ScriptType> _notMade = [];
    /// <summary>Whether a scene is written, which leaves out what is not saved, and not one thing told as it is.</summary>
    private bool _isScene;
    private SceneKept? _kept;
    private Scripts? _scripts;

    internal SceneWriter(GameWorld world, IBufferWriter<byte> output, SceneSaveOptions options)
    {
        World = world;
        _options = options;
        Json = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = options.Indent > 0, IndentSize = Math.Max(1, options.Indent), Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    public GameWorld World { get; }
    public Utf8JsonWriter Json { get; private set; }

    /// <summary>Whether every field is written, those at their defaults too, as an inspector lists them: what keeps
    /// fields beside a component then writes each it has. A value no JSON holds, such as infinity, is then
    /// <c>null</c>.</summary>
    public bool WritesAll { get; internal set; }

    /// <summary>Whether the scripts of a running thing are told that no scene could make again, for one who only looks.</summary>
    internal bool TellsAllScripts { get; init; }

    internal void WriteWhole()
    {
        _isScene = true;
        World.Tree.PlaceTheRest();
        _scripts = World.TryGetModule<Scripts>(out var scripts) ? scripts : null;
        _layers = World.TryGetModule<SceneLayers>(out var layers) ? layers : null;
        if (World.TryGetModule<SceneKept>(out var kept))
        {
            _kept = kept;
            kept.Prune();
        }
        using var asOwn = _kept is not null && _kept.IsInsideInstance(_options.Root) ? _kept.OwnForNow(_options.Root) : null;
        try
        {
            MakeTemplates();
            WriteDocument();
        }
        finally
        {
            foreach (var holder in _holders) World.Tree.Destroy(holder);
            _held.LetGo();
        }
    }

    private void WriteDocument()
    {
        Json.WriteStartObject();
        Json.WriteNumber(Scene.Header, Scene.Version);
        Json.WriteStartArray(Scene.EntitiesKey);
        if (_options.Root.IsNone)
            foreach (var root in World.Tree.ChildrenOf(default))
            {
                if (!_holders.Contains(root.Id)) WriteBranch(root.Id);
            }
        else WriteBranch(_options.Root);
        WriteHungAway();
        Json.WriteEndArray();
        if (_options.Root.IsNone && _kept is { OldConnections: { Count: > 0 } old })
        {
            Json.WriteStartArray(Scene.ConnectionsKey);
            foreach (var connection in old) Json.WriteRawValue(connection, skipInputValidation: true);
            Json.WriteEndArray();
        }
        Json.WriteEndObject();
        Json.Flush();
    }

    /// <summary>Writes an entity with no parent, and then all that hangs from it.</summary>
    private void WriteBranch(EntityId top)
    {
        var ahead = new List<EntityId> { top };
        while (ahead.Count > 0)
        {
            var entity = ahead[^1];
            ahead.RemoveAt(ahead.Count - 1);
            if (_layers?.IsHalfMade(entity) == true || World.Tree.IsHiddenItself(entity) || !IsSaved(entity)) continue;
            WriteOne(entity, writeParent: entity != top);
            World.Tree.AddChildrenAhead(entity, ahead);
        }
    }

    /// <summary>The one that is asked for is written whatever it says.</summary>
    private bool IsSaved(EntityId entity) => entity == _options.Root || World.Tree.IsSaved(entity);

    /// <summary>Whether the scene written will not have the entity, which is not to be saved or hangs from one that is not. What an
    /// instance's file gives it is there all the same.</summary>
    internal bool LeavesOut(EntityId entity)
    {
        if (!_isScene) return false;
        var isPart = _kept?.IsInsideInstance(entity) == true;
        for (var at = entity; !at.IsNone && at != _options.Root; at = World.Tree.ParentOf(at))
            if (!World.Tree.IsSaved(at) && !(isPart && _kept!.IsInsideInstance(at))) return true;
        return false;
    }

    private void WriteOne(EntityId entity, bool writeParent)
    {
        if (_kept?.IsInsideInstance(entity) == true) return;
        if (_layers?.AwayAt(entity) is { SceneFile: null, Scope.Instance: null } away) WriteAway(entity, writeParent, away);
        else if (_kept?.InstanceOf(entity) is { } path && _templates.TryGetValue(path, out var template) && !template.IsNone) WriteInstance(entity, writeParent, path, template);
        else WriteEntity(entity, writeParent);
    }

    private void WriteNames(EntityId entity, bool writeParent)
    {
        Json.WriteString(Scene.UuidKey, UuidInFile(entity).ToString());
        var parent = World.Tree.ParentOf(entity);
        if (writeParent && !parent.IsNone) Json.WriteString(Scene.ParentKey, UuidInFile(parent).ToString());
        else if (parent.IsNone && entity != _options.Root && _kept?.LostParentOf(entity) is { IsNil: false } lost) Json.WriteString(Scene.ParentKey, lost.ToString());
    }

    private void WriteEntity(EntityId entity, bool writeParent)
    {
        var tree = World.Tree;
        Json.WriteStartObject();
        WriteNames(entity, writeParent);
        if (tree.NameOf(entity) is { } name) Json.WriteString(Scene.NameKey, name);
        if (!tree.IsEnabled(entity)) Json.WriteBoolean(Scene.EnabledKey, false);
        var groups = tree.GroupsOf(entity);
        if (groups.Length > 0)
        {
            Json.WriteStartArray(Scene.GroupsKey);
            foreach (var group in groups) Json.WriteStringValue(group);
            Json.WriteEndArray();
        }
        if (_kept?.InstanceOf(entity) is { } instance)
        {
            Json.WriteString(Scene.InstanceKey, instance);
            WriteAsRead(entity);
        }

        ListComponents(entity);
        foreach (var (component, disabled) in _written)
        {
            Json.WritePropertyName(component.Name);
            if (HasEmptyLinks(entity, component.Name, null)) Filled(Captured(() => component.Write(this, entity, disabled), all: WritesAll), entity, component.Name, null).WriteTo(Json);
            else component.Write(this, entity, disabled);
        }
        foreach (var beside in SceneBeside.All) beside.Write(this, entity);
        WriteScripts(entity);
        if (_kept is not null)
            foreach (var (key, json) in _kept.UnknownOf(entity))
            {
                Json.WritePropertyName(key);
                Json.WriteRawValue(json, skipInputValidation: true);
            }
        Json.WriteEndObject();
    }

    /// <summary>Writes what the scene said of an instance over its file when it was read: that file is not there to compare with.</summary>
    private void WriteAsRead(EntityId instance)
    {
        foreach (var key in SceneKept.InstanceKeys)
        {
            if (_kept!.AsRead(instance, key) is not { } json) continue;
            Json.WritePropertyName(key);
            Json.WriteRawValue(json, skipInputValidation: true);
        }
    }

    /// <summary>Puts the components of the entity a scene can hold into <see cref="_written"/>, by their names.</summary>
    private void ListComponents(EntityId entity)
    {
        _written.Clear();
        foreach (var id in World.Entities.ComponentsOf(World.Entities.ArchetypeOf(entity)))
            if (Describe(id) is { Component: { } component } described) _written.Add((component, described.Disabled));
        _written.Sort(static (first, second) => string.CompareOrdinal(first.Component.Name, second.Component.Name));
    }

    /// <summary>The entity's scripts a scene can make again, in the order they were added, then the ones kept of types
    /// no assembly here has.</summary>
    private void WriteScripts(EntityId entity)
    {
        var scripts = _scripts?.ListOn(entity);
        var unknown = _kept?.UnknownScriptsOf(entity) ?? [];
        var any = unknown.Count > 0;
        if (!any && scripts is not null)
            foreach (var script in scripts)
                if (Writable(script))
                {
                    any = true;
                    break;
                }
        if (!any) return;
        Json.WriteStartArray(ScriptsKey);
        if (scripts is not null)
            foreach (var script in scripts)
                if (!Writable(script)) continue;
                else if (HasEmptyLinks(entity, null, script)) Filled(Captured(() => WriteScript(script), all: WritesAll), entity, null, script).WriteTo(Json);
                else WriteScript(script);
        foreach (var json in unknown) Json.WriteRawValue(json, skipInputValidation: true);
        Json.WriteEndArray();
    }

    private bool Writable(Script script)
    {
        if (script.Stopped) return false;
        if (TellsAllScripts) return true;
        if (script.FromLegacyScene) return false;
        if (script.ScriptType.CanCreate) return true;
        if (_notMade.Add(script.ScriptType))
            Diagnostics.Log.Warning($"{script.ScriptType.Name} is not saved in the scene: each of its constructors takes arguments, and one with none, private if need be, lets a scene make it");
        return false;
    }

    private void WriteScript(Script script)
    {
        var type = script.ScriptType;
        Json.WriteStartObject();
        Json.WriteString(ScriptTypeKey, type.EncodedName);
        if (!script.Enabled) Json.WriteBoolean(EnabledKey, false);
        if (script.Pause != PauseBehavior.Pausable) Member(Scene.PauseKey, (long)script.Pause, PauseNames);
        type.Write(this, script);
        if (script is IScriptVariables own) own.WriteVariables(this);
        Json.WriteEndObject();
    }

    /// <summary>The scene component a component id is, and whether it is the twin a switched-off one is held under.</summary>
    private (SceneComponent? Component, bool Disabled) Describe(ushort id)
    {
        if (_byId.TryGetValue(id, out var known)) return known;
        return _byId[id] = SceneComponents.Of(World.Entities, id);
    }

    // ---- What the generated code writes with ----------------------------------------------------

    /// <summary>An entity by its UUID, given one when it has none; <c>null</c> for none.</summary>
    public void Entity(string key, EntityId entity)
    {
        if (IsNone(entity)) Json.WriteNull(key);
        else Json.WriteString(key, UuidInFile(entity).ToString());
    }

    /// <summary>An asset by its id alone: <c>uid://…</c>; <c>null</c> for none.</summary>
    public void Asset(string key, AssetId id)
    {
        if (id.IsNone) Json.WriteNull(key);
        else Json.WriteString(key, Spell(id));
    }

    public void Number(string key, float number)
    {
        Json.WritePropertyName(key);
        Number(number);
    }

    public void Number(string key, double number)
    {
        Json.WritePropertyName(key);
        Number(number);
    }

    /// <summary>An enum member by its name, or its number when it has none.</summary>
    public void Member(string key, long value, ReadOnlySpan<string> names)
    {
        Json.WritePropertyName(key);
        MemberValue(value, names);
    }

    /// <summary>A name kept in bytes: the text before the first zero.</summary>
    public void Text(string key, ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        Json.WriteString(key, end < 0 ? bytes : bytes[..end]);
    }

    /// <summary>A resource by the id of the asset it was loaded from; <c>null</c> for none. One made in memory, as the shape of a
    /// primitive, is left out: a file cannot say it, and what made it makes it again.</summary>
    public void Resource<T>(string key, Handle<T> handle) where T : class
    {
        if (!WritesAll && !handle.IsNone && _options.Resources is { } resources && resources.IdOf(handle).IsNone) return;
        Json.WritePropertyName(key);
        ResourceValue(handle);
    }

    /// <summary>What a plugin gave out, by its name: see <see cref="ISceneNamed{TSelf}"/>.</summary>
    public void Named<T>(string key, T value) where T : struct, ISceneNamed<T>
    {
        Json.WritePropertyName(key);
        T.Write(this, value);
    }

    // A script's values, with no key: what follows a key the generated code wrote, or an item of a list.

    public void Number(float number)
    {
        if (WritesAll && !float.IsFinite(number)) Json.WriteNullValue();
        else Json.WriteNumberValue(number);
    }

    public void Number(double number)
    {
        if (WritesAll && !double.IsFinite(number)) Json.WriteNullValue();
        else Json.WriteNumberValue(number);
    }

    /// <summary>A text, or <c>null</c>.</summary>
    public void TextValue(string? text)
    {
        if (text is null) Json.WriteNullValue();
        else Json.WriteStringValue(text);
    }

    /// <summary>An entity by its UUID, given one when it has none; <c>null</c> for none.</summary>
    public void EntityValue(EntityId entity)
    {
        if (IsNone(entity)) Json.WriteNullValue();
        else Json.WriteStringValue(UuidInFile(entity).ToString());
    }

    private bool IsNone(EntityId entity) => entity.IsNone || !World.Entities.IsAlive(entity) || LeavesOut(entity);

    /// <summary>An entity of this world by its UUID; <c>null</c> for none, or one of another world.</summary>
    public void EntityValue(GameEntity entity) =>
        EntityValue(entity.IsNone || !ReferenceEquals(entity.World, World) ? default : entity.Id);

    public void AssetValue(AssetId id)
    {
        if (id.IsNone) Json.WriteNullValue();
        else Json.WriteStringValue(Spell(id));
    }

    private string Spell(AssetId id) => _options.Resources?.Assets.Spell(id) ?? id.ToString();

    public void NamedValue<T>(T value) where T : struct, ISceneNamed<T> => T.Write(this, value);

    /// <summary>As <see cref="Member"/>; <paramref name="names"/> are by the members' values, empty where there is
    /// none.</summary>
    public void MemberValue(long value, ReadOnlySpan<string> names)
    {
        if ((ulong)value < (ulong)names.Length && names[(int)value].Length > 0) Json.WriteStringValue(names[(int)value]);
        else Json.WriteNumberValue(value);
    }

    public void ResourceValue<T>(Handle<T> handle) where T : class
    {
        if (handle.IsNone)
        {
            Json.WriteNullValue();
            return;
        }
        if (_options.Resources is null && WritesAll)
        {
            Json.WriteNullValue();
            return;
        }
        var resources = _options.Resources ?? throw new InvalidOperationException("a scene that holds resources is written with the resource manager that loaded them");
        AssetValue(resources.IdOf(handle));
    }

    /// <summary>A vector as the list of its numbers, <c>[x, y]</c>.</summary>
    public void VectorValue(Vector2 vector) => Numbers([vector.X, vector.Y]);

    public void VectorValue(Vector3 vector) => Numbers([vector.X, vector.Y, vector.Z]);

    public void VectorValue(Vector4 vector) => Numbers([vector.X, vector.Y, vector.Z, vector.W]);

    /// <summary>A rotation as the list of its four numbers, <c>[x, y, z, w]</c>.</summary>
    public void VectorValue(Quaternion rotation) => Numbers([rotation.X, rotation.Y, rotation.Z, rotation.W]);

    private void Numbers(ReadOnlySpan<float> numbers)
    {
        Json.WriteStartArray();
        foreach (var number in numbers) Number(number);
        Json.WriteEndArray();
    }
}
