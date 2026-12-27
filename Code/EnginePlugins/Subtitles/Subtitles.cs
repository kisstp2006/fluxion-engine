// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Application;
using Fluxion.Core.Configuration;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.UI;
using Fluxion.RendererCore.UI;

namespace Fluxion.Plugins.Subtitles;

/// <summary>A world's subtitles: the lines of the sounds heard now, drawn at the bottom of the screen, or its top, over everything of the
/// interface's. They follow each <see cref="AudioPlayer"/> as it is held, sought in and played faster, and in a headset they
/// stand with the interface.
/// <code>
/// var subtitles = World.Module&lt;Subtitles&gt;();
/// subtitles.PlayerLevel = SubtitleLevel.SpeechAndSounds;   // the menu's choice, kept from run to run
/// subtitles.PlayerSize = 1.5f;
/// </code></summary>
public sealed class Subtitles : WorldModule, IReloader
{
    /// <summary>How small and how large a player may have them.</summary>
    public const float LeastPlayerSize = 0.5f, MostPlayerSize = 3;
    /// <summary>What the kept level is while the player has chosen none.</summary>
    private const int NotChosen = -1;
    private static readonly IntCVar SavedLevel = new("subtitles.level", NotChosen, "What is put in words: 0 nothing, 1 speech, 2 speech and sounds; -1 as the game has it",
                                                     CVarFlags.Save, NotChosen, (int)SubtitleLevel.SpeechAndSounds);
    private static readonly FloatCVar SavedSize = new("subtitles.size", 1, "How large the player has the subtitles, on top of what the game has",
                                                      CVarFlags.Save, LeastPlayerSize, MostPlayerSize);

    private const float ShareOfScreen = 0.9f, Corner = 4;
    private const ushort LineGap = 4, SpeakerGap = 8, PaddingAcross = 10, PaddingDown = 4;
    /// <summary>Over the interface's own windows, under a tooltip.</summary>
    private const short Over = short.MaxValue - 1;

    private readonly GameApplication _application;
    private readonly SubtitleSettings _settings;
    /// <summary>Each clip's words, once they were looked for: none for a clip with no file beside it.</summary>
    private readonly Dictionary<AudioClipId, Handle<SoundWords>> _words = [];
    private readonly List<(SpokenLine Line, float Loudness)> _heard = [];
    private readonly List<SpokenLine> _lines = [];

    internal Subtitles(GameApplication application, SubtitleSettings settings) => (_application, _settings) = (application, settings);

    /// <summary>What the player is shown, as the project has it until the player chooses. Kept from run to run, for every
    /// world.</summary>
    public SubtitleLevel PlayerLevel
    {
        get => SavedLevel.Value == NotChosen ? _settings.Level : (SubtitleLevel)SavedLevel.Value;
        set => SavedLevel.Value = (int)value;
    }

    /// <summary>How large the player has them, one for as the game made them. Kept from run to run.</summary>
    public float PlayerSize { get => SavedSize.Value; set => SavedSize.Value = value; }

    /// <summary>The lines shown now, the newest last.</summary>
    public IReadOnlyList<SpokenLine> Lines => _lines;

    /// <summary>Whether they are drawn. A game that shows <see cref="Lines"/> in its own way turns this off.</summary>
    public bool Draws { get; set; } = true;

    /// <summary>What a line's text is in the player's language, by its <see cref="SpokenLine.Key"/>; null, or a null from it, is as
    /// the file has it.</summary>
    public Func<string, string?>? Translate { get; set; }

    protected override void Initialize() => _application.Resources.AddReloader(this);

    /// <summary>The words files there were none of: one that is read already is read again by itself.</summary>
    IEnumerable<string> IReloader.Files => World.TryGetModule<WorldSounds>(out var sounds) ? _words.Where(static known => known.Value.IsNone).Select(known => sounds.Sounds.PathOf(known.Key)).OfType<string>().Select(static path => Path.ChangeExtension(path, SoundWords.Extension)) : [];

    /// <summary>One that is written while its sound is played already is looked for again.</summary>
    ReloadWork? IReloader.Reload(string path)
    {
        foreach (var (clip, words) in _words)
            if (words.IsNone) _words.Remove(clip);
        return null;
    }

    /// <summary>Looks at every sound for what is being said.</summary>
    internal void Listen()
    {
        _heard.Clear();
        var level = PlayerLevel;
        if (level != SubtitleLevel.Off && World.TryGetModule<WorldSounds>(out var sounds))
            foreach (var chunk in World.Entities.Query<AudioPlayer>())
            {
                var players = chunk.Column<AudioPlayer>(0);
                var entities = chunk.Entities;
                for (var row = 0; row < players.Length; row++)
                {
                    ref var player = ref players[row];
                    if (player.Voice == 0) continue;
                    ref var voiced = ref sounds.Find(player.Voice, entities[row]);
                    // Its words are read while it is still too faint, to be there once it is not.
                    if (WordsOf(sounds.Sounds, player.Clip) is not { } words || Unsafe.IsNullRef(ref voiced) || voiced.Loudness < _settings.LeastLoudness) continue;
                    foreach (var line in words.Lines)
                    {
                        if (line.From > player.Position) break;
                        if (player.Position < line.To && (level == SubtitleLevel.SpeechAndSounds || !line.IsSound)) Hear(line, voiced.Loudness);
                    }
                }
            }
        if (_heard.Count > _settings.MostLines)
        {
            _heard.Sort(static (one, other) => other.Loudness.CompareTo(one.Loudness));
            _heard.RemoveRange(_settings.MostLines, _heard.Count - _settings.MostLines);
        }
        // A line keeps its place among the others while it lasts.
        for (var index = _lines.Count - 1; index >= 0; index--)
            if (IndexOf(_lines[index]) < 0) _lines.RemoveAt(index);
        foreach (var (line, _) in _heard)
            if (!_lines.Contains(line)) _lines.Add(line);
    }

    /// <summary>One sound from several places at once is one line, as loud as the loudest.</summary>
    private void Hear(SpokenLine line, float loudness)
    {
        var known = IndexOf(line);
        if (known < 0) _heard.Add((line, loudness));
        else if (_heard[known].Loudness < loudness) _heard[known] = (line, loudness);
    }

    private int IndexOf(SpokenLine line)
    {
        for (var index = 0; index < _heard.Count; index++)
            if (_heard[index].Line == line) return index;
        return -1;
    }

    internal ushort FontIn(Interface layer) => layer.FontOf(_settings.Font);

    private SoundWords? WordsOf(Sounds sounds, AudioClipId clip)
    {
        ref var words = ref CollectionsMarshal.GetValueRefOrAddDefault(_words, clip, out var known);
        if (!known && sounds.PathOf(clip) is { } path && Path.ChangeExtension(path, SoundWords.Extension) is var beside && _application.Files.Exists(beside))
            words = _application.Resources.LoadAsync<SoundWords>(beside);
        return _application.Resources.Get(words);
    }

    internal unsafe void Draw(Ui ui, ushort leastFontSize, ushort font)
    {
        if (!Draws || _lines.Count == 0) return;
        // The first element of a frame is the whole interface's ground, over which the others stand. Where nothing else has laid one,
        // this is it; after another it is nothing.
        ui.Empty(new Declaration { Width = Sizing.Grow(), Height = Sizing.Grow(), Passthrough = true });
        var size = Math.Max((ushort)MathF.Round(_settings.FontSize * PlayerSize), leastFontSize);
        var top = _settings.Place == SubtitlePlace.Top;
        var edge = (byte)(top ? AlignY.Top : AlignY.Bottom);
        var floating = new Floating
        {
            Attach = Attach.Root, ZIndex = Over, Offset = new(0, top ? _settings.FromTop : -_settings.FromBottom),
            Anchor = new Anchor { ElementX = AlignX.CenterX, ElementY = edge, ParentX = AlignX.CenterX, ParentY = edge },
        };
        ui.Open(new Declaration
        {
            Width = Sizing.Percent(ShareOfScreen), Direction = Direction.TopToBottom, AlignX = AlignX.CenterX, Gap = LineGap, Passthrough = true, Floating = &floating,
        });
        foreach (var line in _lines)
        {
            ui.Open(new Declaration
            {
                Width = Sizing.Fit(0, _settings.LineWidth * PlayerSize), Gap = SpeakerGap, Padding = Padding.Xy(PaddingAcross, PaddingDown),
                CornerRadius = Corners.All(Corner), BackgroundColor = new Color(0, 0, 0, _settings.BackDarkness), Passthrough = true,
            });
            if (line.Speaker.Length > 0)
                ui.Text(line.SpeakerBytes, new TextStyle { Font = font, FontSize = size, Color = ColorOf(line.Speaker), Wrap = WrapMode.None });
            var text = line.Key.Length > 0 && Translate?.Invoke(line.Key) is { } translated ? translated : line.Text;
            ui.Text(line.BytesOf(text), new TextStyle { Font = font, FontSize = size, Color = ToUi(line.IsSound ? _settings.SoundColor : _settings.TextColor) });
            ui.Close();
        }
        ui.Close();
    }

    private Color ColorOf(string speaker)
    {
        foreach (var (name, color) in _settings.Speakers)
            if (name == speaker) return ToUi(color);
        if (_settings.OtherSpeakers.Length == 0) return ToUi(_settings.TextColor);
        // The same in every run, which a string's own hash is not.
        var sum = 0u;
        foreach (var letter in speaker) sum = sum * 31 + letter;
        return ToUi(_settings.OtherSpeakers[sum % (uint)_settings.OtherSpeakers.Length]);
    }

    private static Color ToUi(Fluxion.Core.Graphics.Color color) => new(color.R, color.G, color.B, color.A);

    public override void Dispose()
    {
        _application.Resources.RemoveReloader(this);
        foreach (var words in _words.Values) _application.Resources.Release(words);
        base.Dispose();
    }
}

/// <summary>Finds and draws the lines once the sounds have been looked at, in a paused world too.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
internal sealed class ShowSubtitles : GameSystem
{
    protected override void Update()
    {
        var subtitles = World.Module<Subtitles>();
        subtitles.Listen();
        if (World.TryGetModule<Interface>(out var layer) && layer.Ui is { } ui) subtitles.Draw(ui, layer.LeastFontSize, subtitles.FontIn(layer));
    }
}
