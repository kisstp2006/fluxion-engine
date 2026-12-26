// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Renderer2D;

namespace Fluxion.Renderer3D;

/// <summary>Makes meshes, materials, pictures and surface shaders something a resource manager keeps: each made in code, by an import or
/// a test; and IES profiles, read from their files. With <see cref="Graphics3D"/> materials, pictures and shaders are read from
/// files too (<see cref="MaterialFiles"/>, <see cref="PictureFiles"/>), and what reads them stays when a renderer asks for
/// the same resources to be kept.</summary>
public static class Resources3D
{
    public static void MakeKeepable(ResourceManager resources)
    {
        Add(new MadeInCode<Mesh3D>());
        Add(new MadeInCode<Material>());
        Add(new MadeInCode<Picture>());
        Add(new MadeInCode<SurfaceShader3D>());
        Add(new MadeInCode<PicturePass>());
        Add(new MadeInCode<PassShader>());
        Add(new IesLoader());
        Add(new LightmapLoader());

        void Add<T>(ResourceLoader<T> loader) where T : class
        {
            if (!resources.Loads<T>()) resources.AddLoader(loader);
        }
    }

    private sealed class MadeInCode<T> : ResourceLoader<T, T> where T : class
    {
        protected override T Decode(byte[] bytes, string path) =>
            throw new InvalidDataException($"{path}: a {typeof(T).Name} is made with its model or in code, not read from a file of its own");

        protected override T Create(T decoded, string path) => decoded;

        public override void Prepare(T made)
        {
            // Its first drawing cuts it into meshlets where that is not done.
            if (made is Mesh3D mesh) _ = mesh.Meshlets;
        }

        public override void Release(T resource)
        {
            if (resource is Mesh3D mesh) mesh.OnLetGo();
            if (resource is Picture picture) picture.OnLetGo();
            base.Release(resource);
        }
    }
}
