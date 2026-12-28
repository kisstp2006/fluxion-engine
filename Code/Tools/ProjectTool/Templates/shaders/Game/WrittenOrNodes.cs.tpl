namespace {{Namespace}};

using Fluxion.Plugins.UI;
using Fluxion.Renderer3D;

/// <summary>Puts a graph of nodes in the place of a written shader and back again, by the action graph while the camera is at the stand it is
/// on. Both have the same look and the same values; which of the two you like better to work with is up to you.</summary>
public sealed class WrittenOrNodes : Script
{
    /// <summary>What wears the written shader's material to begin with.</summary>
    public Component<Material3D> Thing;
    /// <summary>The same made of nodes. A small ball inside the plinth wears it from the beginning on, so that its shader is made before you ask for it.</summary>
    public Handle<Material> Nodes;
    /// <summary>The words on the screen that say in which file it is.</summary>
    public Component<Label> Source;
    /// <summary>What they say while the nodes are seen.</summary>
    public string Told = "";

    private Handle<Material> _written;
    private Stand? _stand;
    private bool _ofNodes;

    protected override void OnStart() => (_written, _stand) = (Thing.Value.Material, Entity.GetScript<Stand>());

    protected override void OnUpdate(float delta)
    {
        if (_stand is null) return;
        if (_ofNodes && !_stand.IsSeen) Wear(false);
        if (!_stand.IsSeen) return;
        if (Input.Actions["graph"].JustPressed)
        {
            Wear(!_ofNodes);
            Source.Entity.SetUiText(_ofNodes ? Told : _stand.Source);
        }
        if (_ofNodes) TakeOverValues();
    }

    protected override void OnStop()
    {
        if (_ofNodes && Thing.Exists) Wear(false);
    }

    private void Wear(bool ofNodes)
    {
        _ofNodes = ofNodes;
        Thing.Value.Material = ofNodes ? Nodes : _written;
    }

    /// <summary>The graph's values have the shader's names, so what a script gives the one the other can have too.</summary>
    private void TakeOverValues()
    {
        if (Application.Resources.Get(_written) is not { } written || Application.Resources.Get(Nodes) is not { } nodes) return;
        foreach (var (name, value) in written.SurfaceValues) nodes.SurfaceValues[name] = value;
        nodes.Changed();
    }
}
