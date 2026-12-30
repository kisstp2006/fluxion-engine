// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>A track that is keys: a value at each of some times, and the way from one to the next.</summary>
public abstract class KeyedTrack : TimelineTrack
{
    private const string UpdateField = "update", StepsWord = "discrete", WayWord = "continuous";

    private protected const string FollowsField = "follows";
    private const string KeysField = "keys";

    /// <summary>In the order of their times.</summary>
    public List<TimelineKey> Keys { get; private set; } = [];

    /// <summary>The track whose keys it plays, by its id, in place of keys of its own: one curve then moves many things. Empty for none.</summary>
    public string Follows { get; set; } = "";

    /// <summary>Whether each value is held until the next key, as an asset always is, rather than gone away from smoothly.</summary>
    public bool Steps { get; set; }

    public override float End => Keys.Count == 0 ? 0 : Keys[^1].Time;

    /// <summary>This track as it is played, with the keys at the end of what it follows.</summary>
    /// <param name="followed">The one that it follows, the one that this follows, and so on.</param>
    internal KeyedTrack WithKeysOf(IEnumerable<KeyedTrack> followed)
    {
        var played = (KeyedTrack)MemberwiseClone();
        foreach (var track in followed) played.TakeFrom(track);
        return played;
    }

    /// <summary>Has the keys of a track in place of its own, and what else of it this one has not.</summary>
    private protected virtual void TakeFrom(KeyedTrack followed) => (Keys, Steps) = (followed.Keys, followed.Steps);

    /// <summary>The key whose value a track that steps has at a time: the last that has come, and the first before any has.</summary>
    internal int IndexAt(float time)
    {
        var (from, to) = (0, Keys.Count);
        while (from < to)
        {
            var middle = (from + to) / 2;
            if (Keys[middle].Time <= time) from = middle + 1;
            else to = middle;
        }
        return Math.Max(from - 1, 0);
    }

    protected internal override void Read(TimelineObject json)
    {
        Steps = json.Text(UpdateField) switch
        {
            "" or WayWord => false,
            StepsWord => true,
            _ => throw json.Wrong(UpdateField, $"must be '{WayWord}' or '{StepsWord}'"),
        };
        foreach (var key in json.List(KeysField))
            Keys.Add(new TimelineKey(key.Time("time"), key.Json("value")) { Ease = EaseOf(key), In = key.Handle("in"), Out = key.Handle("out") });
        Sort(Keys, static key => key.Time);
        Follows = json.Text(FollowsField);
        if (Follows.Length > 0 && Keys.Count > 0) throw json.Wrong(KeysField, $"cannot be combined with '{FollowsField}'");
    }

    protected internal override void Write(TimelineWriter json)
    {
        if (Steps) json.Text(UpdateField, StepsWord);
        json.Text(FollowsField, Follows);
        if (Follows.Length > 0) return;
        json.List(KeysField, Keys, static (json, key) =>
        {
            json.Json("time", TimelineText.Of(key.Time));
            json.Json("value", key.Value);
            if (key.Ease != Ease.Linear) json.Text("ease", Easing.NameOf(key.Ease));
            json.Handle("in", key.In);
            json.Handle("out", key.Out);
        });
    }

    private static Ease EaseOf(TimelineObject key)
    {
        var name = key.Text("ease");
        var ease = Easing.Parse(name);
        return name.Length == 0 || Easing.NameOf(ease) == name ? ease : throw key.Wrong("ease", $"is '{name}', which does not exist");
    }
}

/// <summary>Moves a field of a component: <c>Transform3D.position</c>, a part of one, <c>Sprite.tint.a</c>, or several of one component that a
/// vector's parts go to in turn, <c>Transform2D.x,y</c>. A field that holds an asset, a text or another thing that has no way between two values goes
/// from one to the next at its key. Naming one of these, it moves in place of a component's field a bone of the role's skeleton (its
/// <c>position</c>, <c>rotation</c> or <c>scale</c>), a morph of its mesh, one of a person's bones by VRM's name, or an avatar's expression (their
/// <c>weight</c>).</summary>
public sealed class PropertyTrack(string field = "") : ValueTrack
{
    internal const string KindName = "property";

    public override string Kind => KindName;

    /// <summary>The component's name in a scene, a dot, and the field's: <c>SpotLight3D.intensity</c>.</summary>
    public string Field { get; set; } = field;
    public string Bone { get; set; } = "";
    public string Morph { get; set; } = "";
    public string Humanoid { get; set; } = "";
    public string Expression { get; set; } = "";

    /// <summary>Whether it is a component's field that it moves, and not something of a skeleton, a mesh or an avatar.</summary>
    public bool MovesField => Bone.Length == 0 && Morph.Length == 0 && Humanoid.Length == 0 && Expression.Length == 0;

    protected internal override void Read(TimelineObject json)
    {
        (Bone, Morph, Humanoid, Expression) = (json.Text("bone"), json.Text("morph"), json.Text("humanoid"), json.Text("expression"));
        Field = Morph.Length > 0 || Expression.Length > 0 ? TrackProperties.Weight : json.Name("field");
        base.Read(json);
    }

    protected internal override void Write(TimelineWriter json)
    {
        json.Text("bone", Bone);
        json.Text("morph", Morph);
        json.Text("humanoid", Humanoid);
        json.Text("expression", Expression);
        json.Text("field", Field);
        base.Write(json);
    }

    protected internal override void ReadAhead(TimelineAssets assets)
    {
        if (MovesField) assets.ReadFor(PropertyField.ResolveWhole(Field)?.Component.Name ?? "", Keys);
    }

    protected internal override TrackPlaying? Bind(TrackBinder binder) => binder.WithKeys(this) is { } track ? PropertyPlaying.Of(track, binder) : null;
}

/// <summary>Moves a field of a C# script of the role: <c>Door</c>'s <c>speed</c>.</summary>
public sealed class ScriptTrack(string script = "", string field = "") : ValueTrack
{
    internal const string KindName = "script";

    public override string Kind => KindName;

    /// <summary>The script's name in a scene.</summary>
    public string Script { get; set; } = script;
    /// <summary>The field's name in a scene.</summary>
    public string Field { get; set; } = field;

    protected internal override void Read(TimelineObject json)
    {
        (Script, Field) = (json.Name("script"), json.Name("field"));
        base.Read(json);
    }

    protected internal override void Write(TimelineWriter json)
    {
        json.Text("script", Script);
        json.Text("field", Field);
        base.Write(json);
    }

    protected internal override void ReadAhead(TimelineAssets assets) => assets.ReadFor(Script, Keys);

    protected internal override TrackPlaying? Bind(TrackBinder binder) => binder.WithKeys(this) is { } track ? ScriptPlaying.Of(track, binder) : null;
}

/// <summary>Switches the role on and off, with all that is under it: keys of <c>true</c> and <c>false</c>. What it was before the first of them it is
/// until then.</summary>
public sealed class SwitchTrack : KeyedTrack
{
    internal const string KindName = "switch";
    internal const string On = "true", Off = "false";

    public override string Kind => KindName;

    protected internal override TrackPlaying? Bind(TrackBinder binder) => binder.WithKeys(this) is { } track ? SwitchPlaying.Of(track, binder) : null;

    protected internal override void Read(TimelineObject json)
    {
        base.Read(json);
        for (var at = 0; at < Keys.Count; at++)
            if (Keys[at].Value is not (On or Off)) throw json.Wrong("keys", $"contain {Keys[at].Value} at {TimelineText.Of(Keys[at].Time)} s, but a switch must be {On} or {Off}");
    }
}
