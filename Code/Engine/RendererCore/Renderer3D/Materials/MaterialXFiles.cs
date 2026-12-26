// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json.Nodes;
using Fluxion.Core.Assets;
using Fluxion.MaterialGraphs;

namespace Fluxion.Renderer3D;

/// <summary>Has the materials of a MaterialX document read as <c>.mat3d</c> files: <c>res://paint.mtlx#Red</c> by its name, and
/// <c>res://paint.mtlx</c> as the first of them, with the shader of what its graph works out.</summary>
internal sealed class MaterialXFiles : GraphFiles
{
    protected override GraphTarget Target => MaterialX.Target;

    protected override JsonObject Said(GraphMaterial material, WrittenMaterial written, List<string> notes)
    {
        var names = new AssetNames();
        var made = MaterialXSurfaces.Read(material, written, (picture, _) => names.Give<Picture>(picture), notes);
        return JsonNode.Parse(MaterialFile.Written(made, names))!.AsObject();
    }
}
