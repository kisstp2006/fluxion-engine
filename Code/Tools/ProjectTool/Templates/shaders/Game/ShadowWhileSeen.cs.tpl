namespace {{Namespace}};

using Fluxion.Renderer3D;

/// <summary>Lets the lamp it is on, below a stand, cast shadows only while the camera is there: from afar they are not missed, and two dozen
/// lamps that cast them take a tenth of the time of a frame.</summary>
public sealed class ShadowWhileSeen : Script
{
    private Stand? _stand;

    protected override void OnStart() => _stand = Entity.Parent.GetScript<Stand>();

    protected override void OnUpdate(float delta) => Entity.Get<Shadow3D>().Value.Enabled = _stand is { IsSeen: true };
}
