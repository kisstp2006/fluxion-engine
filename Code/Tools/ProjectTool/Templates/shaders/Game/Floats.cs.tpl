namespace {{Namespace}};

using Fluxion.Renderer3D;

/// <summary>Sails round on the waves of a shader. The graphics card moves the water's corners and tells nobody, so this reckons the same
/// waves once more: Height here is height_at in Waves.shader3d, and the numbers of both are those in the material.</summary>
public sealed class Floats : Script
{
    /// <summary>The water's material, which has the numbers of the waves.</summary>
    public Handle<Material> Water;
    /// <summary>How far from the middle it sails.</summary>
    [Range(0, 5), Unit("m")] public float Radius = 0.36f;
    /// <summary>How long once round takes.</summary>
    [Range(1, 120), Unit("s")] public float Seconds = 26;
    /// <summary>How deep it lies in the water.</summary>
    [Range(0, 0.1), Unit("m")] public float Draught = 0.012f;
    /// <summary>How long the boat is: so far apart the water is asked for how it leans.</summary>
    [Range(0.01, 1), Unit("m")] public float Length = 0.12f;

    protected override void OnUpdate(float delta)
    {
        if (Application.Resources.Get(Water) is null) return;
        var (sine, cosine) = MathF.SinCos((float)Time.Elapsed * MathF.Tau / Seconds);
        var (at, ahead) = (new Vector2(cosine, sine) * Radius, new Vector2(-sine, cosine));
        // Where the water is before the boat and behind it, and on either side, says how the boat leans.
        var near = Length / 2;
        var aside = new Vector2(-ahead.Y, ahead.X);
        var forward = new Vector3(ahead.X, (Height(at + ahead * near) - Height(at - ahead * near)) / (2 * near), ahead.Y);
        var right = new Vector3(aside.X, (Height(at + aside * near) - Height(at - aside * near)) / (2 * near), aside.Y);
        ref var place = ref Entity.Get<Transform3D>().Value;
        place.Position = new Vector3(at.X, Height(at) - Draught, at.Y);
        place.Rotation = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, forward, Vector3.Cross(right, forward)));
    }

    /// <summary>How high the water is at a place, as the shader has it.</summary>
    private float Height(Vector2 place)
    {
        // A shader's clock begins anew every hour.
        var time = (float)(Time.Elapsed % 3600) * Number("speed");
        var turns = MathF.Tau / Number("wave_length");
        var one = MathF.Sin(Vector2.Dot(place, new(0.8f, 0.6f)) * turns + time);
        var two = MathF.Sin(Vector2.Dot(place, new(-0.45f, 0.89f)) * turns * 1.63f + time * 1.27f);
        var three = MathF.Sin(Vector2.Dot(place, new(0.95f, -0.3f)) * turns * 2.7f + time * 1.9f);
        return Number("wave_height") * (one + two * 0.5f + three * 0.22f);
    }

    private float Number(string value) => Application.Resources.Read(Water, default, value).X;
}
