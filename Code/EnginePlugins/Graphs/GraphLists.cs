// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Reflect;

namespace Fluxion.Plugins.Scripting;

/// <summary>
/// The sorts of lists a graph may have, by what is in them: each a type of the scripting API, a whole number that names one of the world's
/// <see cref="ScriptLists"/>, and the functions behind its name that the nodes for lists call. <c>NumberList.loop</c> gives what a loop goes
/// over, and <c>done</c> takes it back.
/// </summary>
internal abstract class GraphLists(string name, string item, string title)
{
    /// <summary>What a list is given by when code was built that gives or takes it: the generator writes the same names.</summary>
    public static readonly GraphLists[] All =
    [
        new Of<float>("NumberList", "float", "list of numbers"),
        new Of<int>("WholeList", "int", "list of whole numbers"),
        new Of<bool>("YesNoList", "bool", "list of yes or no"),
        new OfTexts("TextList", ApiTypeNames.Text, "list of texts"),
        new OfThings("ThingList", ApiTypeNames.Handle, "list of things"),
        new Of<Vector2>(nameof(Vector2) + "List", nameof(Vector2), "list of places in 2D"),
        new Of<Vector3>(nameof(Vector3) + "List", nameof(Vector3), "list of places in 3D"),
        new Of<Color>(nameof(Color) + "List", nameof(Color), "list of colours"),
        new OfAssets("AssetList", nameof(AssetId), "list of files"),
    ];

    public string Name => name;
    public string Item => item;
    public string Title => title;

    public static GraphLists? Named(string name) => Array.Find(All, kind => kind.Name == name);

    /// <summary>The functions of every sort, and the records they hold for a game no other assembly of which describes them.</summary>
    public static ScriptApiPart Described() => new("the lists", 0)
    {
        Types =
        [
            Record<Vector2>(new("X", "float", 0), new("Y", "float", 4)),
            Record<Vector3>(new("X", "float", 0), new("Y", "float", 4), new("Z", "float", 8)),
            Record<Color>(new("R", "float", 0), new("G", "float", 4), new("B", "float", 8), new("A", "float", 12)),
            Record<Id.Uuid>(new("A", "ulong", 0), new("B", "ulong", 8)),
            Record<AssetId>(new ApiField(nameof(AssetId.Uuid), nameof(Id.Uuid), 0)),
        ],
        Functions = [.. All.SelectMany(kind => kind.Functions())],
    };

    private static ApiType Record<T>(params ApiField[] fields) where T : unmanaged =>
        new(typeof(T).Name, ApiTypeKind.Record, Marshal.SizeOf<T>(), ApiCall.AlignmentOf<T>()) { Fields = fields };

    /// <summary>A new list for a graph's variable, until it is let go of.</summary>
    public abstract ulong Keep(ScriptLists lists);

    protected abstract ApiFunction[] Functions();

    /// <summary>The handle of a list of C#'s; null for anything else.</summary>
    public abstract ulong? HandleOf(object? list);

    /// <summary>The list a handle names, as C# has it: a <see cref="ScriptList{T}"/>.</summary>
    public abstract object Held(ScriptLists lists, ulong handle);

    /// <summary>Puts what one list holds into another, in place of what was there.</summary>
    public abstract void Fill(ScriptLists lists, ulong into, ulong from);

    /// <summary>What a list holds, for a list that is made later: for <see cref="Fill(ScriptLists, ulong, object)"/>.</summary>
    public abstract object Copy(ScriptLists lists, ulong list);

    /// <summary>Puts a copy's items into a list, in place of what was there.</summary>
    public abstract void Fill(ScriptLists lists, ulong into, object copy);

    /// <summary>How many are in a list.</summary>
    public abstract int CountOf(ScriptLists lists, ulong list);

    /// <summary>Writes a list as a JSON list, as a scene keeps it: a thing by its UUID, a file by its own.</summary>
    /// <param name="item">What the reflection registry knows of an item.</param>
    public abstract void Write(SceneWriter scene, ReflectType item, ulong list);

    /// <summary>Puts what a scene keeps as a JSON list into a list, in place of what was there.</summary>
    /// <param name="things">The things among it, as the scene's reader found them.</param>
    public abstract void Read(ScriptLists lists, ReflectType item, ulong list, string json, IReadOnlyList<EntityId>? things);

    /// <summary>Writes how many are in a list, and the first of them, for a person: nothing for one that is gone.</summary>
    /// <param name="item">How one of them is written.</param>
    public abstract void Write(ref ShortLine line, ScriptLists lists, ulong list, ValueText item);

    /// <summary>One whose items are of <typeparamref name="T"/>.</summary>
    internal abstract class With<T>(string name, string item, string title) : GraphLists(name, item, title)
    {
        public override ulong Keep(ScriptLists lists) => ApiCall.HandleOf(lists.Keep<T>());

        protected abstract T Taken(ApiArgs args, int index);
        protected abstract void Give(ApiResult result, T item);
        protected abstract void Write(SceneWriter scene, ReflectType type, T item);
        protected abstract T Read(ReflectType type, JsonElement item);

        public override ulong? HandleOf(object? list) => list is ScriptList<T> held ? ApiCall.HandleOf(held) : null;

        public override object Held(ScriptLists lists, ulong handle) => handle == 0 ? default(ScriptList<T>) : lists.Find<T>(handle);

        public override void Fill(ScriptLists lists, ulong into, ulong from) => lists.Find<T>(into).Fill(from == 0 ? default : lists.Find<T>(from));

        public override object Copy(ScriptLists lists, ulong list) => list == 0 ? Array.Empty<T>() : lists.Find<T>(list).Items.ToArray();

        public override void Fill(ScriptLists lists, ulong into, object copy) => Fill(lists.Find<T>(into), (T[])copy);

        private protected static void Fill(ScriptList<T> into, IEnumerable<T> items)
        {
            into.Clear();
            foreach (var item in items) into.Add(item);
        }

        public override int CountOf(ScriptLists lists, ulong list) => list == 0 ? 0 : lists.Find<T>(list).Count;

        public override void Write(SceneWriter scene, ReflectType type, ulong list)
        {
            scene.Json.WriteStartArray();
            if (list != 0)
                foreach (var item in scene.World.Lists.Find<T>(list)) Write(scene, type, item);
            scene.Json.WriteEndArray();
        }

        protected abstract void Write(ref ShortLine line, GameWorld world, T item, ValueText text);

        public override void Write(ref ShortLine line, ScriptLists lists, ulong list, ValueText item)
        {
            if (!lists.TryFind<T>(list, out var found)) return;
            line.Add(found.Count);
            var at = 0;
            for (; at < found.Count && !line.IsFull; at++)
            {
                line.Add(at == 0 ? ": " : ", ");
                Write(ref line, lists.World, found[at], item);
            }
            if (at < found.Count) line.Cut();
        }

        public override void Read(ScriptLists lists, ReflectType type, ulong list, string json, IReadOnlyList<EntityId>? things)
        {
            using var given = JsonDocument.Parse(json);
            var items = new List<T>();
            foreach (var item in given.RootElement.EnumerateArray()) items.Add(Read(type, item));
            Fill(lists.Find<T>(list), items);
        }

        /// <summary>The place of the first that is the same as an argument, or less than nought.</summary>
        protected virtual int Find(ScriptList<T> list, ApiArgs args, int index)
        {
            var sought = Taken(args, index);
            var items = list.Items;
            for (var at = 0; at < items.Length; at++)
                if (EqualityComparer<T>.Default.Equals(items[at], sought)) return at;
            return -1;
        }

        private static ScriptList<T> List(ApiArgs args, int index = 0) => ApiCall.FromHandle<ScriptList<T>>(args.At<ulong>(index));

        private static ScriptLists Lists => ApiCall.Current<GameWorld>().Lists;

        protected override ApiFunction[] Functions()
        {
            ApiParameter list = new("list", Name), one = new("item", Item), at = new("index", "int");
            return
            [
                new($"{Name}.count", "How many are in it.", [list], "int", static (args, result) => result.Set(List(args).Count), pure: true),
                new($"{Name}.at", "The one at a place, the first at 0.", [list, at], Item, (args, result) => Give(result, List(args)[args.At<int>(1)]), pure: true),
                new($"{Name}.has", "Whether one like it is in it.", [list, one], "bool", (args, result) => result.Set(Find(List(args), args, 1) >= 0), pure: true),
                new($"{Name}.add", "Puts one more at its end.", [list, one], null, (args, _) => List(args).Add(Taken(args, 1))),
                new($"{Name}.remove", "Takes the first like it out, and says whether there was one.", [list, one], "bool", (args, result) =>
                {
                    var of = List(args);
                    var found = Find(of, args, 1);
                    if (found >= 0) of.RemoveAt(found);
                    result.Set(found >= 0);
                }),
                new($"{Name}.fill", "Makes it hold what another does, each going its own way after.", [list, new("from", Name)], null, static (args, _) => List(args).Fill(List(args, 1))),
                new($"{Name}.taken", "It as it is now, for a loop over it.", [list], Name, static (args, result) => result.Set(ApiCall.HandleOf(Lists.Loop(List(args))))),
                new($"{Name}.done", "The loop over it is over.", [list], null, static (args, _) => Lists.Done(List(args))),
            ];
        }
    }

    internal class Of<T>(string name, string item, string title) : With<T>(name, item, title) where T : unmanaged
    {
        protected override T Taken(ApiArgs args, int index) => args.At<T>(index);
        protected override void Give(ApiResult result, T item) => result.Set(item);
        protected override unsafe void Write(ref ShortLine line, GameWorld world, T item, ValueText text) => text.Write(ref line, (byte*)&item, world);
        // Not written raw, which would stand on one line with its neighbours.
        protected override unsafe void Write(SceneWriter scene, ReflectType type, T item)
        {
            using var json = JsonDocument.Parse(new Value(type, &item).ToJsonUtf8());
            json.RootElement.WriteTo(scene.Json);
        }

        protected override unsafe T Read(ReflectType type, JsonElement given)
        {
            T item = default;
            new Value(type, &item).FromJson(given.GetRawText());
            return item;
        }
    }

    private sealed class OfAssets(string name, string item, string title) : Of<AssetId>(name, item, title)
    {
        protected override void Write(SceneWriter scene, ReflectType type, AssetId item) => scene.AssetValue(item);
        protected override AssetId Read(ReflectType type, JsonElement item) => item.ValueKind == JsonValueKind.String ? AssetId.Parse(item.GetString()!) : base.Read(type, item);
    }

    private sealed class OfThings(string name, string item, string title) : With<Entity>(name, item, title)
    {
        protected override Entity Taken(ApiArgs args, int index) => ApiCall.FromHandle<Entity>(args.At<ulong>(index));
        protected override void Give(ApiResult result, Entity item) => result.Set(item.Id.Value);

        protected override unsafe void Write(ref ShortLine line, GameWorld world, Entity item, ValueText text)
        {
            var handle = item.Id.Value;
            text.Write(ref line, (byte*)&handle, world);
        }

        // One that is gone is not kept, as a variable that holds it is not.
        protected override void Write(SceneWriter scene, ReflectType type, Entity item)
        {
            if (item.IsAlive) scene.EntityValue(item);
        }

        protected override Entity Read(ReflectType type, JsonElement item) => throw new NotSupportedException("a thing is found by the scene's reader");

        public override void Read(ScriptLists lists, ReflectType type, ulong list, string json, IReadOnlyList<EntityId>? things) =>
            Fill(lists.Find<Entity>(list), (things ?? []).Select(lists.World.EntityOf));
    }

    private sealed class OfTexts(string name, string item, string title) : With<string>(name, item, title)
    {
        protected override string Taken(ApiArgs args, int index) => args.Text(index);
        protected override void Give(ApiResult result, string item) => result.SetText(item);
        protected override void Write(ref ShortLine line, GameWorld world, string item, ValueText text) => line.Add(item);
        protected override void Write(SceneWriter scene, ReflectType type, string item) => scene.Json.WriteStringValue(item);
        protected override string Read(ReflectType type, JsonElement item) => item.GetString() ?? "";

        // Compared where it lies, so that looking for a text makes none.
        protected override int Find(ScriptList<string> list, ApiArgs args, int index)
        {
            var sought = args.Chars(index);
            var items = list.Items;
            for (var at = 0; at < items.Length; at++)
                if (sought.SequenceEqual(items[at])) return at;
            return -1;
        }
    }
}
