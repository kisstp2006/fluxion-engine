using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Flies straight on until something stops it, and hurts that if it has a life.</summary>
public sealed class Shot : Script
{
    /// <summary>How fast it flies.</summary>
    [Unit("tiles/s"), Range(1, 60)] public float Speed = 17;
    /// <summary>How long it flies before it goes out.</summary>
    [Unit("s"), Range(0.05, 10)] public float FlyTime = 0.8f;
    /// <summary>How many hits it takes from what it meets.</summary>
    [Range(0, 100)] public int Hits = 1;
    /// <summary>What stops it.</summary>
    [LayersOf(LayerKind.Physics2D)] public uint StoppedBy = 1;

    private Vector2 _way, _from;
    private float _left, _tileSize;

    protected override void OnStart() => _tileSize = this.Need<Arena>()?.TileSize ?? 1;

    /// <summary>Is seen from so many pixels ahead on. What stands nearer to where it is shot from stops it too.</summary>
    public void Fly(Vector2 from, Vector2 way, float ahead)
    {
        (_from, _way, _left) = (from, way, FlyTime);
        ref var place = ref Entity.Get<Transform2D>().Value;
        // It is not seen on the way here from where it ended last.
        (place.Position, place.Rotation, place.Interpolate) = (from + way * ahead, MathF.Atan2(way.Y, way.X), false);
    }

    protected override void OnFixedUpdate(float delta)
    {
        ref var place = ref Entity.Get<Transform2D>().Value;
        place.Interpolate = true;
        place.Position += _way * Speed * _tileSize * delta;
        _left -= delta;
        var met = World.Module<PhysicsWorld2D>().CastRay(_from, place.Position, StoppedBy);
        _from = place.Position;
        if (met is { } hit) Land(hit);
        else if (_left <= 0) GoOut();
    }

    private void GoOut()
    {
        var shot = Entity;
        shot.Enabled = false;
    }

    private void Land(RayHit2D met)
    {
        GoOut();
        if (World.EntityOf(met.Body).GetScript<Life>() is { } life && life.Lose(Hits, _way)) Entity.Parent.Send(new Shots.Hit(met.Point));
        Entity.Parent.Send(new Shots.Landed(met.Point, _way));
    }
}
