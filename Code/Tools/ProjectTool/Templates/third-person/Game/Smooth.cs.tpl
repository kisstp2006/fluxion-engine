namespace {{Namespace}};

/// <summary>What several scripts need for things to move softly.</summary>
public static class Smooth
{
    /// <summary>A share from nought to one that begins and ends slowly.</summary>
    public static float Step(float share) => share * share * (3 - 2 * share);

    /// <summary>How much of what is missing is made up for in this frame. It comes out alike however many frames there are in a second:
    /// <c>height = float.Lerp(height, wanted, Smooth.Share(5, delta))</c>.</summary>
    /// <param name="speed">More is there sooner.</param>
    public static float Share(float speed, float delta) => 1 - MathF.Exp(-speed * delta);

    /// <summary>Where a thing is drawn in the world, whatever it hangs from: between its last two fixed steps.</summary>
    public static Vector3 PlaceDrawn(this Component<Transform3D> thing)
    {
        var world = thing.Entity.World;
        world.Module<Transforms3D>().TryResolve(thing.Entity.Id, thing.Value, world.Time.Alpha, out var drawn);
        return drawn.Position;
    }
}
