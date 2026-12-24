// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;

namespace Fluxion.Renderer2D;

// Animations whose files changed, read again and exchanged under the ids they have: what plays them goes on with the new ones.
public sealed partial class SpriteFramesLibrary : IReloader
{
    IEnumerable<string> IReloader.Files => _byAsset.Keys.Select(_files.Assets.PathOf).OfType<string>();

    ReloadWork? IReloader.Reload(string path)
    {
        foreach (var (asset, frames) in _byAsset)
            if (_files.Assets.PathOf(asset) == path) return new ReloadedFrames(this, path, frames);
        return null;
    }

    private sealed class ReloadedFrames(SpriteFramesLibrary library, string path, SpriteFramesId frames) : ReloadWork
    {
        private byte[]? _file;

        public override void Read() => _file = library._files.ReadBytes(path);

        public override bool Take(long until)
        {
            var read = SpriteFramesFile.Read(_file, path, library._textures);
            var before = library._held[(int)frames.Index]!;
            library._held[(int)frames.Index] = read;
            // Only now, as the pictures of both are the same mostly and would be read from the disk again.
            foreach (var frame in before.Animations.SelectMany(animation => animation.Frames)) library._textures.Release(frame.Texture);
            return true;
        }
    }
}
