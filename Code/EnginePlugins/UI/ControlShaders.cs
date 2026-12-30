// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using GameColor = Fluxion.Core.Graphics.Color;

namespace Fluxion.Plugins.UI;

/// <summary>Draws a <see cref="ColorRect"/> or a <see cref="TextureRect"/> by a shader of the game's in place of its plain
/// colour or picture; other controls are drawn as they are. The control's place, its clip, its order, its colour and its
/// fade are as without it, and its children are drawn over it. A scene keeps the shader's own values, by name, under
/// <c>values</c>: <c>"ControlShader": { "shader": "uid://…", "values": { "glitch": 0.5, "tint": [1, 0, 0, 1] } }</c>, a
/// colour also as <c>"#rrggbb"</c>, and a picture of the shader's by its id, <c>"noise": "uid://…"</c>. A script sets one with
/// <see cref="ControlShaderExtensions.SetShaderValue(Entity, string, float)"/> and
/// <see cref="ControlShaderExtensions.SetShaderPicture"/>.</summary>
[Component(Name = "ControlShader", SnakeCaseFields = true)]
public struct ControlShader { public Handle<CanvasShader> Shader; }

/// <summary>The values controls give their shaders, by name; one not given is as the shader's file has it.</summary>
public sealed class ControlShaderValues : WorldModule
{
    private const string ValuesKey = "values";
    private const int MostNumbers = 4;

    internal struct Given
    {
        public string Name;
        public Vector4 Value;
        public int Count;
        /// <summary>The id or the path of a picture, for what is no number.</summary>
        public string? Picture;
    }

    /// <summary>One control's: those it gives, and the shader whose names they were last looked for among.</summary>
    internal sealed class Entry
    {
        public readonly List<Given> Values = [];
        private CanvasShader? _checked, _picturesOf;
        private Rhi.Texture[] _pictures = [];

        /// <summary>Writes them over the defaults in <paramref name="block"/>. A name the shader does not have is said in
        /// the log once.</summary>
        public void Put(CanvasShader shader, Span<byte> block)
        {
            foreach (ref readonly var given in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Values))
            {
                var isPicture = given.Picture is not null;
                var index = isPicture ? shader.File.IndexOfPicture(given.Name) : shader.IndexOf(given.Name);
                if (index >= 0 && !isPicture) FlatShader.Put(block, shader.Values[index], given.Value, given.Count);
                if (index < 0 && _checked != shader) Log.Warning($"{shader.Name}: {(isPicture ? "Texture" : "Value")} '{given.Name}' does not exist.");
            }
            _checked = shader;
        }

        /// <summary>The picture given to the shader's own at <paramref name="index"/>; none for one that is not.</summary>
        public Rhi.Texture PictureAt(int index) => index < _pictures.Length ? _pictures[index] : default;

        /// <summary>Finds the pictures given to the shader, once for each time one is given or the shader is another.</summary>
        public void TakePictures(CanvasShader shader, InterfaceAssets assets)
        {
            if (_picturesOf == shader) return;
            _picturesOf = shader;
            _pictures = shader.Pictures.Count == 0 ? [] : new Rhi.Texture[shader.Pictures.Count];
            foreach (var given in Values)
                if (given.Picture is not null && shader.File.IndexOfPicture(given.Name) is >= 0 and var index && assets.LoadPicture(given.Picture) is { } picture)
                    _pictures[index] = assets.TextureOf(picture);
        }

        public void Set(string name, Vector4 value, int count, string? picture = null)
        {
            if (picture is not null || _pictures.Length > 0) _picturesOf = null;
            foreach (ref var given in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Values))
            {
                if (given.Name != name) continue;
                (given.Value, given.Count, given.Picture) = (value, count, picture);
                return;
            }
            Values.Add(new Given { Name = name, Value = value, Count = count, Picture = picture });
            _checked = null;
        }
    }

    private readonly Dictionary<EntityId, Entry> _entries = [];
    private readonly List<EntityId> _gone = [];

    protected override void Initialize() { }

    internal Entry? Of(EntityId entity) => _entries.GetValueOrDefault(entity);

    internal void Set(EntityId entity, string name, Vector4 value, int count, string? picture = null)
    {
        if (!_entries.TryGetValue(entity, out var entry)) _entries[entity] = entry = new Entry();
        entry.Set(name, value, count, picture);
    }

    internal void Sweep()
    {
        _gone.Clear();
        foreach (var id in _entries.Keys)
            if (!World.Entities.IsAlive(id)) _gone.Add(id);
        foreach (var id in _gone) _entries.Remove(id);
    }

#pragma warning disable CA2255 // Scene metadata is registered as soon as the UI assembly loads.
    [ModuleInitializer]
    internal static void Register() => SceneComponentMembers<ControlShader>.Register(ReadValues, WriteValues,
        static (world, entity) => { if (world.TryGetModule<ControlShaderValues>(out var values)) values._entries.Remove(entity); },
        new SceneField(ValuesKey, "Values", typeof(IReadOnlyDictionary<string, Vector4>), new FieldHints("The shader's own values and pictures, by the names its file gives them.")));
#pragma warning restore CA2255

    private static bool ReadValues(SceneReader reader, EntityId entity, ref Utf8JsonReader json)
    {
        if (!json.ValueTextEquals(ValuesKey)) return false;
        json.Read();
        if (json.TokenType != JsonTokenType.StartObject) reader.Fail(ValuesKey, "an object of the shader's values by name");
        var values = reader.World.ModuleOrAdd<ControlShaderValues>();
        while (SceneReader.NextField(ref json))
        {
            var name = json.GetString()!;
            json.Read();
            var (value, count, picture) = ReadValue(reader, name, ref json);
            values.Set(entity, name, value, count, picture);
        }
        return true;
    }

    private static (Vector4 Value, int Count, string? Picture) ReadValue(SceneReader reader, string name, ref Utf8JsonReader json)
    {
        const string Expected = "a number, a list of up to four, a colour as \"#rrggbb\", or a picture's id";
        var value = Vector4.Zero;
        switch (json.TokenType)
        {
            case JsonTokenType.Number:
                return (new Vector4(reader.Single(ref json, name), 0, 0, 0), 1, null);
            case JsonTokenType.String:
            {
                var text = reader.Text(ref json, name);
                if (AssetId.TryParse(text, out _) || text.StartsWith(GameFiles.ProjectScheme, StringComparison.Ordinal)) return (value, 0, text);
                if (text is not ['#', ..] || text.Length is not (7 or 9)
                    || !uint.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex)) reader.Fail(name, Expected);
                else value = NumbersOf(text.Length == 7 ? GameColor.Hex(hex) : GameColor.Hexa(hex));
                return (value, MostNumbers, null);
            }
            case JsonTokenType.StartArray:
            {
                var count = 0;
                while (SceneReader.NextItem(ref json))
                {
                    if (count == MostNumbers) reader.Fail(name, Expected);
                    value[count++] = reader.Single(ref json, name);
                }
                if (count == 0) reader.Fail(name, Expected);
                return (value, count, null);
            }
            default:
                reader.Fail(name, Expected);
                return default;
        }
    }

    private static void WriteValues(SceneWriter writer, EntityId entity)
    {
        var values = writer.World.TryGetModule<ControlShaderValues>(out var module) ? module.Of(entity)?.Values : null;
        if (values is not { Count: > 0 } && !writer.WritesAll) return;
        writer.Json.WriteStartObject(ValuesKey);
        foreach (var given in values ?? [])
        {
            writer.Json.WritePropertyName(given.Name);
            if (given.Picture is { } picture)
            {
                writer.Json.WriteStringValue(picture);
                continue;
            }
            if (given.Count == 1)
            {
                writer.Json.WriteNumberValue(given.Value.X);
                continue;
            }
            writer.Json.WriteStartArray();
            for (var index = 0; index < given.Count; index++) writer.Json.WriteNumberValue(given.Value[index]);
            writer.Json.WriteEndArray();
        }
        writer.Json.WriteEndObject();
    }

    internal static Vector4 NumbersOf(GameColor color) => new(color.R, color.G, color.B, color.A);
}

/// <summary>A control's shader's own values, by the names its file gives them. Setting one the control has already allocates
/// nothing, so a script may each frame.</summary>
public static class ControlShaderExtensions
{
    [ScriptApi, GraphNode("Set control shader value", "Interface", Icon = "sliders", Words = "effect value")]
    public static void SetShaderValue(this Entity entity, string name, float value) => Set(entity, name, new Vector4(value, 0, 0, 0), 1);

    public static void SetShaderValue(this Entity entity, string name, Vector2 value) => Set(entity, name, new Vector4(value, 0, 0), 2);

    public static void SetShaderValue(this Entity entity, string name, Vector3 value) => Set(entity, name, new Vector4(value, 0), 3);

    public static void SetShaderValue(this Entity entity, string name, Vector4 value) => Set(entity, name, value, 4);

    public static void SetShaderValue(this Entity entity, string name, GameColor value) => Set(entity, name, ControlShaderValues.NumbersOf(value), 4);

    /// <summary>Gives the shader the picture <paramref name="picture"/>, an id or a path, for its own of that name; an empty one takes it away.</summary>
    [ScriptApi, GraphNode("Set control shader texture", "Interface", Icon = "picture", Words = "effect texture")]
    public static void SetShaderPicture(this Entity entity, string name, string picture) => entity.World.ModuleOrAdd<ControlShaderValues>().Set(entity.Id, name, default, 0, picture);

    /// <summary>The value the control is drawn with: its own, or the file's default where it has not been given one. A
    /// number is in X; a name the shader does not have is zero.</summary>
    [ScriptApi, GraphNode("Control shader value", "Interface", Icon = "sliders", Words = "effect get")]
    public static Vector4 ShaderValue(this Entity entity, string name)
    {
        var value = ShaderDefault(entity, name);
        if (!entity.World.TryGetModule<ControlShaderValues>(out var values) || values.Of(entity.Id) is not { } entry) return value;
        foreach (var given in entry.Values)
            if (given.Name == name)
                for (var index = 0; index < given.Count; index++) value[index] = given.Value[index];
        return value;
    }

    /// <summary>The value the shader's file gives after <c>=</c>, a number in X; zero for a name it does not have, and
    /// before the shader is loaded.</summary>
    [ScriptApi, GraphNode("Default shader value", "Interface", Icon = "sliders", Words = "effect default")]
    public static Vector4 ShaderDefault(this Entity entity, string name)
    {
        if (!entity.TryGet<ControlShader>(out var control) || !entity.World.TryGetModule<Interface>(out var layer)) return default;
        return layer.Service?.Resources.Get(control.Value.Shader) is { } shader && shader.IndexOf(name) is var index and >= 0 ? shader.Values[index].Default : default;
    }

    private static void Set(Entity entity, string name, Vector4 value, int count) =>
        entity.World.ModuleOrAdd<ControlShaderValues>().Set(entity.Id, name, value, count);
}
