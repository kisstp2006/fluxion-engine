// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.ThirdPerson;
using static System.MathF;
using static Fluxion.SampleMaker.Playground.ToyForms;
using static Fluxion.SampleMaker.ThirdPerson.IslandForms;

namespace Fluxion.SampleMaker.Playground;

/// <summary>What stands still in the starter "physics": the yard, what is round it, and what each stand is built of. Their foot is at nought.</summary>
internal static class YardForms
{
    private const string Court = "Court", Kerb = "Kerb", Grass = "Grass", White = "White", Green = "Green", Light = "Light green";

    public static IEnumerable<(string Name, Form Form)> All()
    {
        // The yard and what is round it.
        yield return ("Court", new Form().Add(new Form().Box(Kerb, new(29.6f, 0.3f, 20.6f), 0.06f), 0, -0.17f, 0).Add(new Form().Box(Court, new(29.1f, 0.3f, 20.1f), 0.03f), 0, -0.15f, 0));
        yield return ("Lawn", Lawn());
        yield return ("Fence", Fence());
        yield return ("Round tree", new Form().Tube(Dark, 12, _ => 0.16f, new(0, -0.1f, 0), new(0, 1.5f, 0)).Add(Ball(Green, 1.05f), 0, 2.2f, 0).Add(Ball(Light, 0.62f), 0.72f, 1.75f, 0.45f).Add(Ball(Light, 0.5f), -0.7f, 2.75f, 0.4f));
        yield return ("Pointed tree", new Form().Tube(Dark, 12, _ => 0.16f, new(0, -0.1f, 0), new(0, 0.9f, 0))
            .Turned(Green, 28, Bent(0.09f, (0, 0.7f), (1.15f, 0.7f), (1.1f, 0.85f), (0.35f, 1.95f), (0, 2)))
            .Turned(Light, 28, Bent(0.08f, (0, 1.55f), (0.92f, 1.55f), (0.87f, 1.7f), (0.25f, 2.65f), (0, 2.7f)))
            .Turned(Green, 28, Bent(0.07f, (0, 2.3f), (0.68f, 2.3f), (0.63f, 2.43f), (0.06f, 3.4f), (0, 3.42f))));
        yield return ("Hedge", new Form().Box(Green, new(2.6f, 0.9f, 0.8f), 0.26f));
        yield return ("House", new Form().Add(new Form().Box(Paint, new(3, 2.4f, 2.6f), 0.07f), 0, 1.2f, 0)
            .Add(new Form().Slab(Dark, 0.06f, 0.02f, new(-0.38f, 0), new(0.38f, 0), new(0.38f, 1.5f), new(-0.38f, 1.5f)), -0.75f, 0, 1.28f)
            .Add(new Form().Slab(White, 0.05f, 0.02f, new(-0.45f, 0), new(0.45f, 0), new(0.45f, 0.8f), new(-0.45f, 0.8f)), 0.7f, 0.9f, 1.28f)
            .Add(new Form().Slab(Blue, 0.08f, 0.02f, new(-0.36f, 0.09f), new(0.36f, 0.09f), new(0.36f, 0.71f), new(-0.36f, 0.71f)), 0.7f, 0.9f, 1.28f)
            .Add(new Form().Slab(Coral, 3.1f, 0.05f, new(-1.8f, 0), new(1.8f, 0), new(0, 1.35f)), 0, 2.36f, -1.55f)
            .Add(new Form().Box(Cream, new(0.45f, 1.1f, 0.45f), 0.04f), 0.9f, 3.15f, -0.4f));
        yield return ("Rainbow", Rainbow());
        foreach (var part in StandParts.All()) yield return part;
    }

    private static Form Ball(string surface, float radius) => new Form().Lump(surface, 10, _ => radius, way => new(way.X, way.Y));

    /// <summary>The grass round the yard: flat where the yard is, and rolling farther out.</summary>
    private static Form Lawn()
    {
        const int rings = 40, around = 72;
        const float flat = 22, radius = 170, apart = 24, high = 3.4f;
        return new Form().Net(Grass, rings + 1, around + 1, (row, column) =>
        {
            var far = radius * Pow(1 - row / (float)rings, 2);
            var (sine, cosine) = SinCos(Tau * column / around);
            var place = new Vector3(far * sine, 0, far * cosine);
            var hills = high * Math.Clamp((far - flat) / 40, 0, 1) * (1 + Uneven.Soft(place / apart, 11));
            return new(place with { Y = hills - 0.12f }, new(place.X, place.Z));
        });
    }

    /// <summary>Two metres of a picket fence along x.</summary>
    private static Form Fence()
    {
        const int pickets = 7;
        const float length = 2;
        var form = new Form();
        foreach (var high in (ReadOnlySpan<float>)[0.24f, 0.62f]) form.Add(new Form().Box(White, new(length, 0.09f, 0.045f), 0.012f), 0, high, -0.03f);
        for (var at = 0; at < pickets; at++)
        {
            var wide = at == 0 ? 0.075f : 0.055f;
            var tall = at == 0 ? 0.98f : 0.86f;
            form.Add(new Form().Slab(White, 0.04f, 0.012f, new(-wide, 0), new(wide, 0), new(wide, tall - 1.1f * wide), new(0, tall), new(-wide, tall - 1.1f * wide)), (at + 0.5f) * length / pickets - length / 2, -0.05f, 0);
        }
        return form;
    }

    /// <summary>Bows of wood that stand in each other.</summary>
    private static Form Rainbow()
    {
        string[] colours = [Coral, Yellow, Cream, Light, Blue];
        const float widest = 5.4f, thick = 0.72f, gap = 0.06f, deep = 1.5f;
        const int steps = 28;
        var form = new Form();
        for (var at = 0; at < colours.Length; at++)
        {
            var outer = widest - at * thick;
            var inner = outer - thick + gap;
            // A bow is a net whose rows go across it, and whose columns go along it.
            ReadOnlySpan<Vector2> across = [new(inner, -deep / 2 + 0.05f), new(inner + 0.05f, -deep / 2), new(outer - 0.05f, -deep / 2), new(outer, -deep / 2 + 0.05f),
                new(outer, deep / 2 - 0.05f), new(outer - 0.05f, deep / 2), new(inner + 0.05f, deep / 2), new(inner, deep / 2 - 0.05f), new(inner, -deep / 2 + 0.05f)];
            var rim = across.ToArray();
            form.Net(colours[at], rim.Length, steps + 1, (row, column) =>
            {
                var (sine, cosine) = SinCos(PI * column / steps);
                return new(new(rim[row].X * cosine, rim[row].X * sine - 0.05f, rim[row].Y), new((float)column / steps, rim[row].Y));
            });
        }
        return form;
    }
}
