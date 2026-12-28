namespace {{Namespace}};

using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

/// <summary>Reads and sets a value of a shader, whether a material on a thing gives it or a pass over the whole picture.</summary>
internal static class ShaderNumbers
{
    extension(ResourceManager resources)
    {
        /// <summary>What the shader's own file says of a value: what it is called, how far it goes and what it is where nothing is given.</summary>
        public ShaderFileValue? ValueOf(Handle<Material> material, Handle<PicturePass> pass, string name)
        {
            var values = resources.Get(material) is { } worn ? resources.Get(worn.Surface)?.Values : resources.Get(pass) is { } laid ? resources.Get(laid.Shader)?.Values : null;
            return values?.FirstOrDefault(value => value.Name == name);
        }

        /// <summary>What the shader has for a value now.</summary>
        public Vector4 Read(Handle<Material> material, Handle<PicturePass> pass, string name)
        {
            var given = resources.Get(material)?.SurfaceValues ?? resources.Get(pass)?.ShaderValues;
            return given is not null && given.TryGetValue(name, out var value) ? value : resources.ValueOf(material, pass, name)?.Default ?? default;
        }

        /// <summary>Gives the shader a value, for all that wears the material.</summary>
        public void Give(Handle<Material> material, Handle<PicturePass> pass, string name, Vector4 value)
        {
            if (resources.Get(material) is { } worn)
            {
                worn.SurfaceValues[name] = value;
                worn.Changed();
            }
            else if (resources.Get(pass) is { } laid) laid.ShaderValues[name] = value;
        }
    }
}
