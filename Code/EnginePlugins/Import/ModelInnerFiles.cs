// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;
using Fluxion.Import;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Import;

/// <summary>Has what is inside a model read as files of their own: its materials as <c>.mat3d</c> files, <c>res://robot.glb#material/2</c>, which
/// a material of the project's own goes on from, and its pictures as they are stored in it, <c>res://robot.glb#image/1</c>. A picture that a
/// material samples otherwise than smooth and repeated has that after its number, <c>#image/1/2</c>, and in an <c>.import</c> of its own.</summary>
internal sealed class ModelInnerFiles : InnerFiles
{
    private const char Separator = '/';
    /// <summary>What a picture is asked for as, however it is stored.</summary>
    private const string AnyPicture = ".png";

    public override IReadOnlyList<string> Endings => ModelImporter.Extensions;

    public override string? EndingOf(string part) =>
        part.StartsWith(ModelResource.MaterialPart + Separator, StringComparison.Ordinal) ? MaterialFile.Extension
        : !part.StartsWith(ModelResource.ImagePart + Separator, StringComparison.Ordinal) ? null
        : part.EndsWith(ImportFile.Extension, StringComparison.Ordinal) ? ImportFile.Extension : AnyPicture;

    public override OpenedFile Open(GameFiles files, string path) => new Model(files, path);

    /// <summary>A model read without what drawing it takes.</summary>
    private sealed class Model : OpenedFile
    {
        private readonly GameFiles _files;
        /// <summary>By its id where it has one, as files name it.</summary>
        private readonly string _path, _name;
        private readonly ModelImportSettings _settings;
        private readonly ImportedModel _model;
        private readonly AssetNames _names = new();
        private Material[]? _materials;

        public Model(GameFiles files, string path)
        {
            (_files, _path) = (files, path);
            _name = files.Assets.TryFindId(path, out var id) ? id.ToString() : path;
            _settings = ImportFile.Read<ModelImportSettings>(files, path);
            _model = ImportedModel.Read(files.ReadBytes(path), new ImportOptions { Flags = ImportFlags.BorrowBytes, Fetch = uri => ModelLoader.ReadBeside(files, path, uri) });
        }

        public override byte[]? Read(string part)
        {
            var isImport = part.EndsWith(ImportFile.Extension, StringComparison.Ordinal);
            var words = (isImport ? part[..^ImportFile.Extension.Length] : part).Split(Separator);
            if (words.Length < 2 || !int.TryParse(words[1], NumberStyles.None, CultureInfo.InvariantCulture, out var index)) return null;
            if (words[0] == ModelResource.MaterialPart)
            {
                _materials ??= MaterialsOf();
                return index < _materials.Length ? MaterialFile.Written(_materials[index], _names) : null;
            }
            if (index >= _model.Images.Count) return null;
            if (isImport) return words.Length > 2 && int.TryParse(words[2], NumberStyles.None, CultureInfo.InvariantCulture, out var sampling) ? PictureFiles.ImportOf((PictureSampling)sampling) : null;
            var image = _model.Images[index];
            return !image.Encoded.IsEmpty ? image.Encoded.ToArray() : image.Uri is { } uri ? ModelLoader.ReadBeside(_files, _path, uri) : null;
        }

        private Material[] MaterialsOf()
        {
            // Which part of a toon character a material draws is told by the meshes.
            if (_model.Materials.Any(material => material.HasMtoon))
            {
                Parallel.For(0, _model.Meshes.Count, BackgroundWork.SharedAlike, mesh => _model.ProcessMesh(mesh, ImportFlags.Toon));
                _model.FinishToon();
            }
            return ModelMeshes3D.MaterialsOf(_model, _settings.Shading, PictureOf);
        }

        /// <summary>A texture's picture by its name: the file its import gives it, the one it has beside the model, or the model's own.</summary>
        private Handle<Picture> PictureOf(TextureRef texture)
        {
            if (texture.IsNone || texture.Image >= _model.Images.Count) return default;
            var image = _model.Images[texture.Image];
            if (_settings.PictureFor(image.Name, texture.Image) is { } given) return _names.Give<Picture>(given);
            var sampling = ModelMeshes3D.SamplingOf(texture.Sampler);
            if (sampling == PictureSampling.Smooth && image.Uri is { } uri && _files.Assets.TryFindId(ModelLoader.PathBeside(_path, uri), out var beside)) return _names.Give<Picture>(beside.ToString());
            var name = _name + AssetDatabase.PartSeparator + ModelResource.PartName(ModelResource.ImagePart, texture.Image);
            return _names.Give<Picture>(sampling == PictureSampling.Smooth ? name : name + Separator + (int)sampling);
        }

        public override void Dispose()
        {
            _model.Dispose();
            base.Dispose();
        }
    }
}
