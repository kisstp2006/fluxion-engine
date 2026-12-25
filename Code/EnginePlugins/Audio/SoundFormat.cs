// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Audio;
using Fluxion.Core.Assets;

namespace Fluxion.Plugins.Audio;

/// <summary>Reads a kind of sound files. A plugin or a game adds a kind by a class:
/// <code>
/// public sealed class TrackerMusic : SoundFormat
/// {
///     public override IReadOnlyList&lt;string&gt; Endings =&gt; [".xm"];
///     public override Clip Load(Device device, ReadOnlySpan&lt;byte&gt; file) { … return device.LoadSamples(samples, channels: 2, sampleRate: 48000); }
/// }
/// </code></summary>
public abstract class SoundFormat : FileFormat
{
    /// <summary>The clip a file holds; what it throws is said in the log with the file's path.</summary>
    public abstract Clip Load(Device device, ReadOnlySpan<byte> file);
}

/// <summary>A kind the engine's own library reads.</summary>
internal abstract class LibrarySounds(ClipFormat format, string ending) : SoundFormat
{
    public override IReadOnlyList<string> Endings { get; } = [ending];
    public override Clip Load(Device device, ReadOnlySpan<byte> file) => device.LoadFile(format, file);
}

internal sealed class WaveSounds() : LibrarySounds(ClipFormat.Wav, ".wav");
internal sealed class VorbisSounds() : LibrarySounds(ClipFormat.Vorbis, ".ogg");
internal sealed class Mp3Sounds() : LibrarySounds(ClipFormat.Mp3, ".mp3");
