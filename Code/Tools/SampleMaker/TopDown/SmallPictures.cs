// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.SampleMaker.Showcase;
using static Fluxion.SampleMaker.TopDown.Solids;

namespace Fluxion.SampleMaker.TopDown;

/// <summary>What flies, shines and lies about: shots, bits, smoke, light and what can be picked up.</summary>
internal static class SmallPictures
{
    /// <summary>White that gets less from the middle to the edge, to be tinted: the light round whatever shines.</summary>
    public static byte[] Halo() => Round(128, away => MathF.Pow(1 - away, 2.4f));

    /// <summary>A shadow: dark to near its edge, and soft there.</summary>
    public static byte[] Shadow() => Round(64, away => 1 - Smooth(0.35f, 1, away), Vector3.Zero);

    /// <summary>A ring that is faint inside, for a blow that spreads.</summary>
    public static byte[] Ripple() => Round(128, away => MathF.Pow(away, 5) * (1 - Smooth(0.86f, 1, away)));

    /// <summary>A drop of light that flies to the right, in white: its tint is the light's colour.</summary>
    public static byte[] Spark()
    {
        const int width = 64, height = 32;
        return new Photo(width, height).Paint(0, 0, width, height, new(width / 2f, height / 2f), at =>
        {
            // Thick before and thin behind.
            var along = Math.Clamp((at.X + 24) / 42, 0, 1);
            var away = Vector2.Distance(at, new(-24 + 42 * along, 0)) / (3 + 10 * along);
            var core = 1 - Smooth(0.35f, 0.75f, away);
            return new(Vector3.One, Math.Clamp(core + 0.55f * MathF.Pow(MathF.Max(1 - away, 0), 1.5f), 0, 1));
        }).ToPng();
    }

    /// <summary>The flash before the barrel, in white.</summary>
    public static byte[] Flash()
    {
        const int side = 96;
        return new Photo(side, side).Paint(0, 0, side, side, new(30, side / 2f), at =>
        {
            var turn = MathF.Atan2(at.Y, at.X);
            // Three tongues, the middle one the longest.
            var reach = 24 + 40 * MathF.Pow(MathF.Max(MathF.Cos(turn * 1.1f), 0), 6) + 18 * MathF.Pow(MathF.Max(MathF.Cos((MathF.Abs(turn) - 0.75f) * 3), 0), 4);
            var away = at.Length() / reach;
            return new(Vector3.One, MathF.Pow(MathF.Max(1 - away, 0), 0.7f));
        }).ToPng();
    }

    /// <summary>What the critters are made of, eight bits beside each other: cogs, springs, screws and pieces of tin. The pieces are white, to be tinted.</summary>
    public static byte[] Bits()
    {
        const int side = 32, count = 8;
        const uint Brass = 0xE0AC50, Steel = 0xA9B2BE, Tin = 0xE4E4E4;
        Model[] bits =
        [
            new Model().Add(Brass, Without(Any(Post(new(0, 0, 0), 9, 5, 1), Around(8, Block(new(10, 0, 2.5f), new(2.6f, 2, 2.5f), 0.8f))), Post(new(0, 0, -5), 4, 20, 0)), 0.8f),
            new Model().Add(Steel, Without(Any(Post(new(0, 0, 0), 6.4f, 5, 1), Around(6, Block(new(7.4f, 0, 2.5f), new(2.2f, 1.8f, 2.5f), 0.7f))), Post(new(0, 0, -5), 2.6f, 20, 0)), 0.8f),
            new Model().Add(Steel, Any([.. Enumerable.Range(0, 5).Select(at => Ring(new(at * 4 - 8, 0, 5), new(1, 0.35f, 0), 5.4f, 1.2f))]), 0.8f),
            new Model().Add(Brass, Any(Rod(new(-8, 0, 3), new(5, 0, 3), 2.2f), Roll(new(7, 0, 4), 5, 2, 1)), 0.8f),
            new Model().Add(Tin, Block(new(0, 0, 3), new(10, 7, 1.6f), 1.4f), 0.6f),
            new Model().Add(Tin, Both(Post(new(-5, -5, 0), 15, 4, 1), Block(new(4, 4, 2), new(9, 8, 4), 1)), 0.6f),
            new Model().Add(Tin, Block(new(0, 0, 3), new(5.5f, 4.5f, 2), 1.6f), 0.6f),
            new Model().Add(Tin, Both(Egg(new(0, 0, 0), new(11, 9, 6)), Above(0)), 0.6f),
        ];
        var photo = new Photo(side * count, side);
        for (var at = 0; at < count; at++) photo.Take(bits[at], at * side, 0, side, side, new(side / 2f, side / 2f + 1.5f));
        return photo.ToPng();
    }

    /// <summary>A puff of smoke in eight steps, in white: a few balls that grow, drift apart and get thin.</summary>
    public static byte[] Smoke()
    {
        const int side = 96, count = 8;
        var photo = new Photo(side * count, side);
        for (var step = 0; step < count; step++)
        {
            var through = (step + 0.5f) / count;
            photo.Paint(step * side, 0, side, side, new(side / 2f), at =>
            {
                var (thick, light) = (0f, 0f);
                for (var ball = 0; ball < 7; ball++)
                {
                    var (sine, cosine) = MathF.SinCos(ball * MathF.Tau / 7 + TiledNoise.OfCell(ball, 1));
                    var radius = (11 + 9 * TiledNoise.OfCell(ball, 3)) * (0.55f + 0.7f * MathF.Sqrt(through));
                    var from = at - new Vector2(cosine, sine) * (5 + 16 * MathF.Sqrt(through)) * (0.55f + 0.45f * TiledNoise.OfCell(ball, 2));
                    var cover = 1 - Smooth(0.72f, 1, from.Length() / radius);
                    if (cover <= thick) continue;
                    (thick, light) = (cover, 0.86f - 0.14f * from.Y / radius);
                }
                return new(new Vector3(light), thick * 0.9f * (1 - through * through));
            });
        }
        return photo.ToPng();
    }

    /// <summary>A heart, full and empty, as the interface shows how many are left.</summary>
    public static byte[] Hearts()
    {
        const int side = 64;
        return new Photo(side * 2, side)
            .Take(new Model().Add(0xFF5C93, Heart(25, 13), 0.75f), 0, 0, side, side, new(side / 2f))
            .Take(new Model().Add(0x4A4266, Heart(25, 5), 0.1f), side, 0, side, side, new(side / 2f)).ToPng();
    }

    /// <summary>A heart that lies in the garden, lit from inside.</summary>
    public static byte[] HeartPickup() => Pickup(0xFF5C93, Heart(16, 5));

    /// <summary>A flash of lightning in a ring, for the stronger shot.</summary>
    public static byte[] BoltPickup() => Pickup(0xFFE35A, Both(Prism([new(4, -17), new(-11, 3), new(-2, 3), new(-5, 17), new(11, -4), new(1, -4)]), Block(new(0, 0, 5), new(20, 20, 4), 2)));

    /// <summary>Where the mouse aims.</summary>
    public static byte[] Crosshair()
    {
        const int side = 48;
        return new Photo(side, side).Paint(0, 0, side, side, new(side / 2f), at =>
        {
            float Covers(float wider)
            {
                var ring = MathF.Abs(at.Length() - 13) - 1.4f - wider;
                var (long_, thin) = (MathF.Max(MathF.Abs(at.X), MathF.Abs(at.Y)), MathF.Min(MathF.Abs(at.X), MathF.Abs(at.Y)));
                var ticks = MathF.Max(MathF.Abs(long_ - 16.5f) - 5 - wider, thin - 1.4f - wider);
                return Math.Clamp(0.5f - MathF.Min(MathF.Min(ring, ticks), at.Length() - 1.9f - wider), 0, 1);
            }
            var (light, dark) = (Covers(0), Covers(1.8f));
            return new(Vector3.Lerp(Model.ColorOf(0x1B1830), Model.ColorOf(0xFFF3B8), light), MathF.Max(light, dark * 0.8f));
        }).ToPng();
    }

    /// <summary>An arrow to the right, for what comes from past the edge of the picture; white, to be tinted.</summary>
    public static byte[] Arrow()
    {
        const int side = 48;
        return new Photo(side, side).Take(new Model().Add(0xF0F0F0, Both(Prism([new(-9, -14), new(15, 0), new(-9, 14), new(-3, 0)]), Block(new(0, 0, 3), new(20, 20, 3), 1)), 0.4f), 0, 0, side, side, new(side / 2f)).ToPng();
    }

    private static byte[] Pickup(uint color, Solid shape)
    {
        const int side = 64;
        return new Photo(side, side).Take(new Model().Add(point => Model.ColorOf(color) * (0.86f + 0.14f * Math.Clamp(point.Z / 9, 0, 1)), shape, shines: true)
            .Add(0xFFF7EC, Ring(new(0, 0, 3), Vector3.UnitZ, 23, 2), shines: true), 0, 0, side, side, new(side / 2f, side / 2f + 1)).ToPng();
    }

    /// <summary>A heart that lies flat, its upper edge up the picture.</summary>
    private static Solid Heart(float half, float height) => point =>
    {
        // One half of it, as both are alike: a square on its corner with a circle over its side.
        var at = new Vector2(MathF.Abs(point.X), -point.Y) / half + new Vector2(0, 0.62f);
        var aside = at.X + at.Y > 1
            ? Vector2.Distance(at, new(0.25f, 0.75f)) - MathF.Sqrt(2) / 4
            : MathF.Sqrt(MathF.Min((at - new Vector2(0, 1)).LengthSquared(), (at - new Vector2(0.5f * MathF.Max(at.X + at.Y, 0))).LengthSquared())) * MathF.Sign(at.X - at.Y);
        aside = aside * half - 3;
        // Round, like a cushion: twice as steep as it is wide at its edge, and level in the middle.
        var up = 1 - Math.Clamp(-aside / height, 0, 1);
        var over = MathF.Abs(point.Z) + (aside > 0 ? 2 * aside : height * (up * up - 1));
        return MathF.Max(over / MathF.Sqrt(5), MathF.Max(aside, MathF.Abs(point.Z) - height));
    };

    /// <summary>Whatever is over these corners, which go round once.</summary>
    private static Solid Prism(Vector2[] corners)
    {
        return point =>
        {
            var at = new Vector2(point.X, point.Y);
            var (nearest, isInside) = (float.MaxValue, false);
            for (int one = 0, before = corners.Length - 1; one < corners.Length; before = one++)
            {
                var (from, to) = (corners[before], corners[one]);
                var along = Math.Clamp(Vector2.Dot(at - from, to - from) / (to - from).LengthSquared(), 0, 1);
                nearest = MathF.Min(nearest, Vector2.Distance(at, Vector2.Lerp(from, to, along)));
                if (to.Y > at.Y != from.Y > at.Y && at.X < (from.X - to.X) * (at.Y - to.Y) / (from.Y - to.Y) + to.X) isInside = !isInside;
            }
            return isInside ? -nearest : nearest;
        };
    }

    private static byte[] Round(int side, Func<float, float> covers, Vector3? color = null) => new Photo(side, side).Paint(0, 0, side, side, new(side / 2f), at =>
        new(color ?? Vector3.One, at.Length() * 2 / side is var away && away < 1 ? covers(away) : 0)).ToPng();

    private static float Smooth(float from, float to, float at)
    {
        at = Math.Clamp((at - from) / (to - from), 0, 1);
        return at * at * (3 - 2 * at);
    }
}
