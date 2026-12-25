// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.UI;

namespace Fluxion.Plugins.Subtitles;

/// <summary>The words of the sounds that are heard, on the screen. Turned on by <c>"Subtitles"</c> in <c>plugins.enabled</c>:
/// every <see cref="AudioPlayer"/> whose sound has a <see cref="SoundWords"/> file beside it is shown from then on, and a world's
/// <see cref="Subtitles"/> is what the game's menu sets.</summary>
[Plugin("Subtitles", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "The words of the sounds that are heard, from a words file beside each sound, at the bottom of the screen.")]
[DependsOn(typeof(AudioPlugin))]
[DependsOn(typeof(UIPlugin))]
public sealed class SubtitlesPlugin : GamePlugin;

/// <summary>How much of what is heard is put in words.</summary>
public enum SubtitleLevel
{
    Off,
    /// <summary>What is said.</summary>
    Speech,
    /// <summary>What is said, and sounds that matter: <c>a door slams</c>.</summary>
    SpeechAndSounds,
}

/// <summary>Where the lines stand on the screen.</summary>
public enum SubtitlePlace { Bottom, Top }

/// <summary>The project's settings for subtitles, in the project file's <c>subtitles</c> section. Sizes are in the
/// interface's units.</summary>
[ProjectSettings("subtitles", Label = "Subtitles")]
public sealed class SubtitleSettings
{
    /// <summary>What a player who has chosen nothing is shown.</summary>
    public SubtitleLevel Level = SubtitleLevel.Speech;
    /// <summary>The most lines shown at once: those of the loudest sounds, as they are heard where the player is.</summary>
    [Usual(1, 10)] public int MostLines = 3;
    /// <summary>A sound heard fainter than this has no words: one is as loud as the sound is.</summary>
    [Range(0, 1)] public float LeastLoudness = 0.05f;
    [Usual(8, 72)] public ushort FontSize = 22;
    /// <summary>The widest a line is before it goes on under itself.</summary>
    [Usual(100, 2000)] public float LineWidth = 760;
    public SubtitlePlace Place = SubtitlePlace.Bottom;
    /// <summary>How far above the bottom of the screen they stand.</summary>
    [Usual(0, 400), UsedWhen(nameof(Place), nameof(SubtitlePlace.Bottom))] public float FromBottom = 48;
    /// <summary>How far below the top of the screen they stand.</summary>
    [Usual(0, 400), UsedWhen(nameof(Place), nameof(SubtitlePlace.Top))] public float FromTop = 48;
    /// <summary>What they are set in; without one, as the interface.</summary>
    [AssetFilter(".ttf", ".otf")] public AssetId Font;
    /// <summary>The colour of what is said, and of the sounds that are put in words.</summary>
    public Color TextColor = new(1, 1, 1);
    public Color SoundColor = new(0.78f, 0.78f, 0.78f);
    /// <summary>How dark the back of a line is, nought to one.</summary>
    [Range(0, 1)] public float BackDarkness = 0.7f;
    /// <summary>The colours of those who speak. One who is not here has one of <see cref="OtherSpeakers"/>,
    /// always the same.</summary>
    public SpeakerColor[] Speakers = [];
    /// <summary>The colours of all other speakers, light enough for a dark back; with none they have the text's.</summary>
    public Color[] OtherSpeakers = [new(1, 0.85f, 0.4f), new(0.55f, 0.85f, 1), new(0.65f, 1, 0.6f), new(1, 0.65f, 0.6f), new(0.85f, 0.7f, 1), new(0.5f, 0.95f, 0.85f)];
}

/// <summary>The colour a speaker's name is shown in: <c>{ "name": "Guard", "color": "#ffcc66" }</c>.</summary>
public sealed record SpeakerColor(string Name, Color Color) : ISettingValue<SpeakerColor>
{
    static bool ISettingValue<SpeakerColor>.TryReadSetting(JsonElement value, [NotNullWhen(true)] out SpeakerColor? read)
    {
        read = null;
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
            || !value.TryGetProperty("color", out var written) || written.ValueKind != JsonValueKind.String || !Color.TryParse(written.GetString(), out var color)) return false;
        read = new SpeakerColor(name.GetString()!, color);
        return true;
    }

    static void ISettingValue<SpeakerColor>.WriteSetting(Utf8JsonWriter writer, SpeakerColor value)
    {
        writer.WriteStartObject();
        writer.WriteString("name", value.Name);
        writer.WriteString("color", value.Color.ToString());
        writer.WriteEndObject();
    }
}

/// <summary>Makes words files loadable, and gives each world its subtitles.</summary>
public sealed class SubtitleService : GameService
{
    private readonly GameApplication _application;
    private readonly SubtitleSettings _settings;

    public SubtitleService(GameApplication application)
        : this(application, application.Plugins.TryGetSettings<SubtitleSettings>(out var settings) ? settings : new SubtitleSettings()) { }

    private SubtitleService(GameApplication application, SubtitleSettings settings)
    {
        (_application, _settings) = (application, settings);
        application.Resources.AddLoader(new SoundWordsLoader());
        application.Resources.AddKind<SoundWords>(SoundWords.Extension);
    }

    /// <summary>Subtitles as <paramref name="settings"/> have them, whatever the project says: for a test.</summary>
    internal static SubtitleService With(GameApplication application, SubtitleSettings settings) => new(application, settings);

    protected override void WorldMade(GameWorld world) => AddTo(world);

    internal Subtitles AddTo(GameWorld world)
    {
        var subtitles = world.AddModule(new Subtitles(_application, _settings));
        world.AddSystem(new ShowSubtitles());
        return subtitles;
    }
}
