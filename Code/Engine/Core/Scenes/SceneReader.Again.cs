// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>Reads one entity of an open scene again after its text was changed, as an editor's world follows its file.</summary>
public sealed partial class SceneReader
{
    private const string AgainSource = "an entity";

    /// <summary>Whether what is read stands for all that was there: a component starts from its defaults, in its place.</summary>
    internal bool ReadsAgain { get; private init; }

    /// <summary>See <see cref="Scene.Follow"/>.</summary>
    internal static unsafe List<string>? Follow(GameWorld world, EntityId entity, ReadOnlySpan<byte> before, ReadOnlySpan<byte> now, SceneLoadOptions options, int index)
    {
        using var was = before.IsEmpty ? null : JsonDocument.Parse(before.ToArray(), HandWrittenJson.Document);
        using var parsed = JsonDocument.Parse(now.ToArray(), HandWrittenJson.Document);
        var isInstance = parsed.RootElement.TryGetProperty(Scene.InstanceKey, out _);
        var changed = new List<string>();
        var gone = new List<string>();
        if (was is not null)
            foreach (var member in was.RootElement.EnumerateObject())
                if (!parsed.RootElement.TryGetProperty(member.Name, out _)) gone.Add(member.Name);
        foreach (var member in parsed.RootElement.EnumerateObject())
        {
            JsonElement old = default;
            var had = was is not null && was.RootElement.TryGetProperty(member.Name, out old);
            if (had && JsonMarshal.GetRawUtf8Value(old).SequenceEqual(JsonMarshal.GetRawUtf8Value(member.Value))) continue;
            changed.Add(member.Name);
            if (member.Name is Scene.UuidKey or Scene.InstanceKey && was is not null) return null;
            // What an instance has otherwise than its own scene, inside it too, is done as the instance is made.
            if (isInstance && was is not null && member.Name is (Scene.ChangesKey or Scene.RemovedKey or Scene.RemovedGroupsKey)) return null;
            if (had && !CanReadOver(member.Name, old, member.Value, isInstance)) return null;
        }
        foreach (var name in gone)
            if (name is Scene.UuidKey or Scene.InstanceKey || isInstance && name is not Scene.ParentKey) return null;

        fixed (byte* whole = now)
        {
            var reader = new SceneReader(world, options, AgainSource, [], []) { _whole = whole, _length = now.Length, _entityIndex = index, ReadsAgain = !isInstance };
            if (reader.ListsProblems) reader._entity = world.Tree.UuidOrNew(entity);
            foreach (var name in gone) reader.TakeAway(entity, name);
            reader.ReadChanged(entity, changed, isInstance);
        }
        return [.. changed, .. gone];
    }

    /// <summary>See <see cref="Scene.FollowSome"/>. What is wrong in it is left to the whole reading, which says where it is.</summary>
    internal static bool FollowSome(GameWorld world, EntityId entity, string key, ReadOnlySpan<byte> given, IReadOnlyList<string>? order, SceneLoadOptions options)
    {
        if (SceneBeside.Find(key) is not { } beside) return false;
        var reader = new SceneReader(world, new SceneLoadOptions { Files = options.Files, Resources = options.Resources, AssetsByPath = options.AssetsByPath, WithoutCode = true }, AgainSource, [], []);
        if (!reader.MayUse(beside.GetType())) return false;
        try
        {
            var json = new Utf8JsonReader(given, HandWrittenJson.Reader);
            return json.Read() && beside.ReadSome(reader, entity, ref json, order);
        }
        catch (Exception wrong) when (wrong is SceneException or FormatException or JsonException) { return false; }
    }

    /// <summary>Whether a key's new value read over the old one leaves what it would have made alone. On an instance what is no
    /// longer said would come from its own scene again, which is not known here.</summary>
    private static bool CanReadOver(string name, JsonElement old, JsonElement now, bool isInstance)
    {
        if (name is Scene.ParentKey or Scene.NameKey or Scene.EnabledKey) return true;
        if (isInstance) return name is not (Scene.ScriptsKey or Scene.RemovedKey or Scene.GroupsKey) && SaysAll(old, now);
        // Texts beside a component's numbers are kept elsewhere, and have no default to go back to there.
        return SceneComponents.Find(name) is not { } component || !HasMembersBeside(component) || SaysAll(old, now);
    }

    private static bool HasMembersBeside(SceneComponent component) => component.HasMembersBeside;

    /// <summary>Whether each field the old value gives is given by the new one too.</summary>
    private static bool SaysAll(JsonElement old, JsonElement now)
    {
        if (old.ValueKind != JsonValueKind.Object) return true;
        if (now.ValueKind != JsonValueKind.Object) return false;
        foreach (var field in old.EnumerateObject())
            if (!now.TryGetProperty(field.Name, out var given) || !SaysAll(field.Value, given)) return false;
        return true;
    }

    private void TakeAway(EntityId entity, string name)
    {
        switch (name)
        {
            case Scene.ParentKey: World.Tree.SetParent(entity, default); return;
            case Scene.NameKey: World.Tree.Rename(entity, null); return;
            case Scene.EnabledKey: World.Tree.SetEnabled(entity, true); return;
            case Scene.GroupsKey: LeaveGroups(entity); return;
            case Scene.ScriptsKey:
                if (World.TryGetModule<SceneKept>(out var scripts)) scripts.DropScripts(entity);
                return;
        }
        if (SceneComponents.Find(name) is { } component && MayUse(component.Type)) component.Remove(World.Entities, entity);
        else if (SceneBeside.Find(name) is { } beside && MayUse(beside.GetType())) beside.TakeOff(World, entity);
        else if (World.TryGetModule<SceneKept>(out var kept)) kept.Drop(entity, name);
    }

    private void LeaveGroups(EntityId entity)
    {
        foreach (var group in World.Tree.GroupsOf(entity).ToArray()) World.Tree.RemoveFromGroup(entity, group);
    }

    private void ReadChanged(EntityId entity, List<string> changed, bool isInstance)
    {
        var tree = World.Tree;
        var json = new Utf8JsonReader(Whole, HandWrittenJson.Reader);
        json.Read();
        Span<char> buffer = stackalloc char[MostKeyLength];
        while (NextField(ref json))
        {
            var name = json.GetString()!;
            if (!changed.Contains(name))
            {
                json.Skip();
                continue;
            }
            var key = json;
            try
            {
                switch (name)
                {
                    case Scene.ParentKey:
                        json.Read();
                        Hang(entity, json.TokenType == JsonTokenType.Null ? default : UuidOf(ref json, name));
                        break;
                    case Scene.ScriptsKey when !isInstance:
                        World.ModuleOrAdd<SceneKept>().DropScripts(entity);
                        goto default;
                    case Scene.GroupsKey when !isInstance:
                        LeaveGroups(entity);
                        goto default;
                    default:
                        bool? on = null;
                        ReadKey(ref json, buffer, entity, isInstance, ref on);
                        if (on is { } given && given != tree.IsEnabled(entity)) tree.SetEnabled(entity, given);
                        break;
                }
            }
            catch (Exception wrong) when (ListsProblems)
            {
                PassOver(ref json, key, wrong);
            }
            (_component, _item, _nested) = ("", -1, "");
        }
    }

    private void Hang(EntityId entity, Fluxion.Id.Uuid parent)
    {
        var above = parent.IsNil ? default : EntityOf(parent);
        if (above.IsNone && !parent.IsNil)
            AddOrThrow(Scene.ParentKey, $"no entity here has the UUID {parent}", SceneProblemKind.MissingEntity);
        World.Tree.SetParent(entity, WithoutCircle(entity, above));
    }

    /// <summary>What an entity is to hang from, or nothing where that is itself or hangs from it, which is a problem of the scene.</summary>
    private EntityId WithoutCircle(EntityId entity, EntityId above)
    {
        if (above.IsNone || above != entity && !World.Tree.IsDescendantOf(above, entity)) return above;
        AddOrThrow(Scene.ParentKey, "an entity cannot hang from itself or from what hangs from it", SceneProblemKind.WrongValue);
        return default;
    }

    private void AddOrThrow(string key, string message, SceneProblemKind kind)
    {
        if (!ListsProblems) throw new SceneException($"{Where(key)}: {message}") { Place = PlaceOf(key), Reason = message, Kind = kind };
        AddProblem(PlaceOf(key), message, kind);
    }
}
