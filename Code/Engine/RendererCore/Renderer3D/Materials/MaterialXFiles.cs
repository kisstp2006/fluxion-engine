// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;

namespace Fluxion.Renderer3D;

/// <summary>Has the materials of a MaterialX document read as <c>.mat3d</c> files: <c>res://paint.mtlx#Red</c> by its name, and
/// <c>res://paint.mtlx</c> as the first of them. So a scene wears one, and a material of the project's own goes on from one.</summary>
internal sealed class MaterialXFiles : InnerFiles
{
    public override IReadOnlyList<string> Endings => [MaterialX.Extension];

    public override string? EndingOf(string part) => MaterialFile.Extension;

    public override OpenedFile Open(GameFiles files, string path) => new Document(files, path);

    private sealed class Document : OpenedFile
    {
        private readonly string _path;
        private readonly AssetNames _names = new();
        private readonly MaterialXDocument _document;
        private readonly HashSet<MaterialXSurface> _told = [];

        public Document(GameFiles files, string path)
        {
            _path = path;
            _document = MaterialX.Read(files.ReadText(path), MaterialX.FolderOf(path), (picture, _) => _names.Give<Picture>(files.Assets.TryFindId(picture, out var id) ? id.ToString() : picture));
            if (_document.Status != MaterialXStatus.Read) throw new InvalidDataException(string.Join("; ", _document.Notes.DefaultIfEmpty("no material is in it")));
            Tell(_document.Notes);
        }

        public override byte[]? Read(string part)
        {
            if (_document.Find(part.Length == 0 ? null : part) is not { } surface) return null;
            if (_told.Add(surface)) Tell(surface.Notes);
            return MaterialFile.Written(surface.Material, _names);
        }

        private void Tell(IReadOnlyList<string> notes)
        {
            foreach (var note in notes) Log.Warning($"{_path}: {note}");
        }
    }
}
