// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Audio;
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;

namespace Fluxion.Plugins.Audio;

// Clips whose files changed, read again and exchanged under the ids they have.
public sealed partial class Sounds : IReloader
{
    /// <summary>Clips another took the place of, that a voice may play still.</summary>
    private readonly List<Clip> _older = [];
    private readonly List<WorldSounds> _worlds = [];

    internal void Join(WorldSounds world) => _worlds.Add(world);

    internal void Leave(WorldSounds world)
    {
        _worlds.Remove(world);
        LetOlderGo();
    }

    /// <summary>The file a clip is of, wherever it is by now, and also where it could not be read so far.</summary>
    private string? FileOf(int index) => _clips[index].Asset is { IsNone: false } asset ? _application.Files.Assets.PathOf(asset) ?? _clips[index].Path : _clips[index].Path;

    IEnumerable<string> IReloader.Files => Enumerable.Range(0, _clips.Count).Select(FileOf).OfType<string>();

    ReloadWork? IReloader.Reload(string path)
    {
        for (var index = 0; index < _clips.Count; index++)
            if (FileOf(index) == path) return new ReloadedClip(this, path);
        return null;
    }

    /// <summary>A sound read again. One that plays once goes on as it began, to its end; one that loops goes on with the new clip, as it would never
    /// come to it otherwise (<see cref="PlayAudio"/>).</summary>
    private sealed class ReloadedClip(Sounds sounds, string path) : ReloadWork
    {
        private byte[] _file = [];

        public override void Read() => _file = sounds._application.Files.ReadBytes(path);

        public override bool Take(long until)
        {
            // The device is its thread's, and keeps a compressed file as it is: this is quick.
            var made = sounds.Read(path, _file);
            var older = default(Clip);
            for (var index = 0; index < sounds._clips.Count; index++)
            {
                if (sounds.FileOf(index) != path) continue;
                older = sounds._clips[index].Clip;
                sounds._clips[index] = (made, sounds._clips[index].Asset, path);
            }
            if (older != default) sounds._older.Add(older);
            sounds.LetOlderGo();
            return true;
        }
    }

    /// <summary>Lets go of the older clips that no voice plays any more: a clip that goes would stop them.</summary>
    internal void LetOlderGo()
    {
        for (var index = _older.Count - 1; index >= 0; index--)
        {
            var clip = _older[index];
            if (_worlds.Exists(world => world.Plays(clip))) continue;
            Device.Unload(clip);
            _older.RemoveAt(index);
        }
    }
}
