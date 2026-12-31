// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Id;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline;

/// <summary>
/// A <c>.timeline</c> file: JSON of who takes part and what each does, every key on a line of its own.
/// <code>
/// {
///   "fluxion_timeline": 1,
///   "length": 12,
///   "rate": 30,
///   "at_end": "put_back",
///   "groups": { "g1": { "name": "Lamps", "color": "#ffcc66" } },
///   "markers": { "m1": { "at": 4, "name": "the door opens", "length": 1.5 } },
///   "roles": {
///     "hero": { "entity": "8f0c…", "name": "Player" },
///     "lamp": { "role": "hero", "path": "Hand/Lamp" }
///   },
///   "tracks": {
///     "t3k9": { "kind": "property", "role": "lamp", "field": "SpotLight3D.intensity", "keys": [
///       { "time": 0, "value": 0 },
///       { "time": 1.5, "value": 4, "in": [-0.4, 0] }
///     ] },
///     "c1rv": { "kind": "curve", "name": "flicker", "keys": [ { "time": 0, "value": 1 }, { "time": 0.4, "value": 0.2 } ] },
///     "l2mp": { "kind": "property", "role": "hero", "field": "PointLight3D.intensity", "group": "g1", "times": 3, "follows": "c1rv" },
///     "n7sh": { "kind": "property", "role": "hero", "field": "Camera3D.field_of_view", "noise": { "strength": 0.5, "speed": 2 } },
///     "k4sd": { "kind": "script", "role": "hero", "script": "Door", "field": "speed", "keys": [] },
///     "a0lm": { "kind": "switch", "role": "lamp", "keys": [ { "time": 2, "value": false } ] },
///     "p2vd": { "kind": "clip", "role": "hero", "blocks": [ { "id": "b1", "at": 0, "library": "uid://…", "clip": "wave", "fade": 0.2 } ] },
///     "s7wn": { "kind": "sprite", "role": "hero", "blocks": [ { "id": "b1", "at": 1, "animation": "run" } ] },
///     "x8qa": { "kind": "sound", "role": "hero", "blocks": [ { "id": "b1", "at": 2, "sound": "uid://…", "bus": "Voice" } ] },
///     "m5rt": { "kind": "event", "marks": [ { "at": 4, "name": "door_opens", "always": true } ] },
///     "z1hh": { "kind": "timeline", "blocks": [ { "id": "b1", "at": 6, "timeline": "uid://…", "roles": { "actor": "hero" } } ] },
///     "c4mr": { "kind": "camera", "blocks": [ { "id": "b1", "at": 0, "camera": "wide" }, { "id": "b2", "at": 3, "camera": "close" } ] },
///     "f8cs": { "kind": "focus", "role": "close", "blocks": [ { "id": "b1", "at": 3, "length": 2, "target": "hero", "humanoid": "head" }, { "id": "b2", "at": 4, "target": "door", "point": [0, 1, 0] } ] }
///   }
/// }
/// </code>
/// A track of a kind that nobody here knows is kept as it is written, said once in the log and passed over. A field that a track of a known kind does
/// not know is passed over too.
/// </summary>
public static class TimelineFile
{
    public const string Header = "fluxion_timeline";
    public const int Version = 1;

    /// <summary>By <see cref="TimelineEnd"/>.</summary>
    private static readonly string[] EndNames = ["keep", "put_back", "hold"];
    private const string TracksField = "tracks", KindField = "kind", RoleField = "role", OffField = "off", GroupsField = "groups", GroupField = "group", MarkersField = "markers", NameField = "name", ColorField = "color", AtField = "at", LengthField = "length";
    private const string Indent = "  ", InnerIndent = Indent + Indent;

    /// <summary>The timeline in a file's bytes.</summary>
    /// <param name="name">The file, for what is said of it.</param>
    /// <exception cref="InvalidDataException">It is no timeline, is of a newer engine, or something in it is wrong: said with its place.</exception>
    public static Timeline Read(ReadOnlyMemory<byte> bytes, string name)
    {
        using var document = Parse(bytes, name);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(Header, out var version))
            throw new InvalidDataException($"{name} is not a timeline: \"{Header}\" is missing");
        var file = new TimelineObject(new TimelineSource(bytes, name), root, "");
        if (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number)) throw file.Wrong(Header, "is not a version number");
        if (number > Version) throw new InvalidDataException($"{name} was saved by a newer engine version. Its format version is {number}, but this engine supports only up to {Version}");

        var timeline = new Timeline { Source = name, Rate = file.Number("rate", Timeline.UsualRate) };
        if (timeline.Rate <= 0) throw file.Wrong("rate", "must be greater than 0");
        if (file.Text("at_end") is { Length: > 0 } end)
        {
            var at = Array.IndexOf(EndNames, end);
            timeline.AtEnd = at >= 0 ? (TimelineEnd)at : throw file.Wrong("at_end", $"must be one of {string.Join(", ", EndNames)}");
        }
        foreach (var (id, json) in file.Named(GroupsField)) timeline.Groups.Add(new TimelineGroup(id) { Name = json.Text(NameField), Color = json.Color(ColorField) });
        foreach (var (id, json) in file.Named(MarkersField))
            timeline.Markers.Add(new TimelineMarker(id, json.Time(AtField)) { Name = json.Text(NameField), Length = json.Seconds(LengthField), Color = json.Color(ColorField) });
        foreach (var (roleName, json) in file.Named("roles")) timeline.Roles.Add(RoleOf(roleName, json));
        foreach (var (id, json) in file.Named(TracksField))
        {
            var track = ReadTrack(id, json);
            if (track is UnknownTrack && !timeline.Tracks.Exists(other => other is UnknownTrack && other.Kind == track.Kind))
                Log.Warning($"{name}: Track type '{track.Kind}' does not exist. Track {id} is kept in the file but not played.");
            timeline.Tracks.Add(track);
        }
        timeline.Length = file.Has(LengthField) ? file.Seconds(LengthField) : timeline.Tracks.Select(track => track.End).DefaultIfEmpty().Max();
        return timeline;
    }

    /// <summary>One track as a file has it, for a tool that reads anew the one that changed.</summary>
    /// <param name="json">The object behind the track's id.</param>
    /// <exception cref="InvalidDataException">Something in it is wrong.</exception>
    public static TimelineTrack ReadTrack(string id, string json, string name)
    {
        ReadOnlyMemory<byte> bytes = Encoding.UTF8.GetBytes(json);
        using var document = Parse(bytes, name);
        return ReadTrack(id, new TimelineObject(new TimelineSource(bytes, name), document.RootElement, ""));
    }

    private static JsonDocument Parse(ReadOnlyMemory<byte> bytes, string name)
    {
        try
        {
            return JsonDocument.Parse(bytes, HandWrittenJson.Document);
        }
        catch (JsonException wrong)
        {
            throw new InvalidDataException($"{name}, line {1 + (wrong.LineNumber ?? 0)}: The content is not valid JSON: {wrong.Message}", wrong);
        }
    }

    private static TimelineRole RoleOf(string name, TimelineObject json)
    {
        var role = new TimelineRole(name) { KnownAs = json.Text(NameField), Under = json.Text(RoleField), Path = json.Has("path") ? json.Text("path") : null };
        if (json.Text("entity") is { Length: > 0 } entity) role.Entity = Uuid.TryParse(entity, out var uuid) ? uuid : throw json.Wrong("entity", "is not a UUID");
        if (role.Entity != default && role.Path is not null) throw json.Wrong("path", "cannot be combined with 'entity'");
        if (role.Under.Length > 0 && role.Path is null) throw json.Wrong(RoleField, "stands without a path from it");
        return role;
    }

    private static TimelineTrack ReadTrack(string id, TimelineObject json)
    {
        var kind = json.Name(KindField);
        var track = TimelineTrackKinds.Make(kind) ?? new UnknownTrack(kind);
        (track.Id, track.Role, track.Group, track.IsOff) = (id, json.Text(RoleField), json.Text(GroupField), json.Flag(OffField));
        track.Read(json);
        return track;
    }

    /// <summary>The text of a timeline's file.</summary>
    public static string Write(Timeline timeline)
    {
        var text = new StringBuilder("{\n");
        void Line(string field, string value, string after = ",\n") => text.Append(Indent).Append(TimelineText.Quoted(field)).Append(": ").Append(value).Append(after);

        Line(Header, Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Line(LengthField, TimelineText.Of(timeline.Length));
        Line("rate", TimelineText.Of(timeline.Rate));
        Line("at_end", TimelineText.Quoted(EndNames[(int)timeline.AtEnd]));
        if (timeline.Groups.Count > 0)
            Named(GroupsField, timeline.Groups, static group => group.Id, static (json, group) =>
            {
                json.Text(NameField, group.Name);
                json.Text(ColorField, group.Color);
            });
        if (timeline.Markers.Count > 0)
            Named(MarkersField, timeline.Markers, static marker => marker.Id, static (json, marker) =>
            {
                json.Json(AtField, TimelineText.Of(marker.At));
                json.Text(NameField, marker.Name);
                json.Number(LengthField, marker.Length);
                json.Text(ColorField, marker.Color);
            });
        Named("roles", timeline.Roles, static role => role.Name, static (json, role) =>
        {
            if (role.Entity != default) json.Text("entity", role.Entity.ToString());
            json.Text(RoleField, role.Under);
            if (role.Path is { } path) json.Json("path", TimelineText.Quoted(path));
            json.Text(NameField, role.KnownAs);
        });
        Named(TracksField, timeline.Tracks, static track => track.Id, WriteTrack, after: "\n");
        return text.Append("}\n").ToString();

        void Named<T>(string field, IReadOnlyList<T> items, Func<T, string> name, Action<TimelineWriter, T> write, string after = ",\n")
        {
            Line(field, "{", "");
            WriteAll(text, items, name, write);
            text.Append(after);
        }
    }

    private static void WriteTrack(TimelineWriter json, TimelineTrack track)
    {
        json.Text(KindField, track.Kind);
        json.Text(RoleField, track.Role);
        json.Text(GroupField, track.Group);
        json.Flag(OffField, track.IsOff);
        track.Write(json);
    }

    /// <summary>The rest of an object that is open: each of <paramref name="items"/> on a line of its own by its name, and the end of it.</summary>
    private static void WriteAll<T>(StringBuilder text, IReadOnlyList<T> items, Func<T, string> name, Action<TimelineWriter, T> write)
    {
        for (var at = 0; at < items.Count; at++)
        {
            var item = items[at];
            text.Append(at == 0 ? "\n" : ",\n").Append(InnerIndent).Append(TimelineText.Quoted(name(item))).Append(": ");
            if (item is UnknownTrack unknown) text.Append(unknown.Json);
            else TimelineWriter.OnOneLine(text, InnerIndent, json => write(json, item));
        }
        text.Append(items.Count == 0 ? "}" : $"\n{Indent}}}");
    }
}

/// <summary>Reads <c>.timeline</c> files.</summary>
internal sealed class TimelineLoader : ResourceLoader<Timeline, Timeline>
{
    public override IReadOnlyList<string> Endings => [Timeline.Extension];
    public override bool Reloads(string part) => part.Length == 0;

    protected override Timeline Decode(byte[] bytes, string path) => TimelineFile.Read(bytes, path);

    protected override Timeline Create(Timeline decoded, string path) => decoded;
}
