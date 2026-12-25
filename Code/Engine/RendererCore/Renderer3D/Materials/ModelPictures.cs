// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Image;
using Fluxion.Import;

namespace Fluxion.Renderer3D;

/// <summary>The pictures of a model that is being read, each compressed once and kept for the next run
/// (<see cref="PictureCache"/>): what <see cref="Find"/> finds need not be decoded. Several images are gone through at once,
/// each by one thread.</summary>
/// <param name="limits">What the model's import and the project say of its pictures.</param>
public sealed class ModelPictures(ImportedModel model, PictureLimits limits)
{
    private readonly bool[] _numbers = ModelMeshes3D.NumberImages(model);
    private readonly Picture?[] _found = new Picture?[model.Images.Count];

    /// <summary>Whether an earlier run made the image's picture; to be asked before the importer decodes the image.</summary>
    public bool Find(int image)
    {
        var read = model.Images[image];
        if (!IsKept(read) || PictureCache.Find(read.Encoded, MadeAs(image), limits.InMemory) is not { } kept) return false;
        _found[image] = new Picture(kept.Width, kept.Height, kept.Format, kept.Kept) { Name = read.Name, Source = read.Encoded.ToArray() };
        return true;
    }

    /// <summary>The picture that was found, or what the importer made of the image, which is kept then.</summary>
    internal Picture? Of(int image)
    {
        if (_found[image] is { } found) return found;
        var read = model.Images[image];
        var made = ModelMeshes3D.PictureOf(read, default, _numbers[image]);
        // Only what took long to make: texels that were not compressed are as soon decoded again.
        if (made is null || !(ModelMeshes3D.IsCompressed(read.Format) && IsKept(read))) return made;
        var kept = PictureCache.Keep(read.Encoded, MadeAs(image), limits.InMemory, made);
        return new Picture(kept.Width, kept.Height, kept.Format, kept.Kept) { Name = made.Name, Sampling = made.Sampling, Source = made.Source };
    }

    /// <summary>Whether it is compressed here: a DDS holds its blocks already.</summary>
    private bool IsKept(ModelImage image) => !limits.Uncompressed && Image.Image.KindOf(image.Encoded) != ImageKind.None;

    /// <summary>What decides, beside its file, how the importer makes a picture of an image.</summary>
    private string MadeAs(int image) => $"model {(int)model.Images[image].Usage} {(_numbers[image] ? "numbers" : "colours")} at most {limits.MaxSize}";
}
