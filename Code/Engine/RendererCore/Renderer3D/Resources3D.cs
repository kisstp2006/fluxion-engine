// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;

namespace Fluxion.Renderer3D;

/// <summary>Makes meshes, materials and pictures something a resource manager keeps: each made in code, by an import or
/// a test, and read from no file of its own; and IES profiles, read from theirs.</summary>
public static class Resources3D
{
    public static void MakeKeepable(ResourceManager resources)
    {
        resources.AddLoader(new MadeInCode<Mesh3D>());
        resources.AddLoader(new MadeInCode<Material>());
        resources.AddLoader(new MadeInCode<Picture>());
        resources.AddLoader(new IesLoader());
        resources.AddLoader(new LightmapLoader());
    }

    private sealed class MadeInCode<T> : ResourceLoader<T, T> where T : class
    {
        protected override T Decode(byte[] bytes, string path) =>
            throw new InvalidDataException($"{path}: a {typeof(T).Name} is made with its model or in code, not read from a file of its own");

        protected override T Create(T decoded, string path) => decoded;

        public override void Release(T resource)
        {
            if (resource is Mesh3D mesh) mesh.OnLetGo();
            base.Release(resource);
        }
    }
}
