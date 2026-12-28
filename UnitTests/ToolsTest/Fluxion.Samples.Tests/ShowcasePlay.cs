// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Spatial;
using Fluxion.Platform;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Showcase;

namespace Fluxion.Samples.Tests;

/// <summary>The showcase of shaders, gone through with the keys: every stand once, and what each of the scripts tells a shader.</summary>
[Plays("shaders", nameof(Showcase))]
internal static class ShowcasePlay
{
    private const int Themes = 6, OfATheme = 4, FramesToArrive = 90, FramesToChange = 20, FramesToWatch = 30;

    public static void Run(GameApplicationOptions options, string? pictures)
    {
        using var game = new PlayedGame(options);
        // That nothing is drawn without a graphics card is told as it starts.
        var warnings = Log.WarningCount;
        game.Start();
        var world = game.State!.World;
        var camera = world.FindScript<TourCamera>()!;
        // In the scene theme stands after theme, each from the front to the back.
        var stands = StandsOf(camera);
        Check.True(stands.Length == Themes * OfATheme && stands.DistinctBy(stand => stand.Title).Count() == stands.Length, $"{stands.Length} stands of {Themes} themes, each called something else");
        Check.True(stands.All(stand => stand is { About.Length: > 0, Source.Length: > 0 }), "each says what its shader asks and in which file it is");
        Check.True(stands.All(stand => stand.Title.Contains(Plaque(stand), StringComparison.OrdinalIgnoreCase)), "and has its name before it");
        var shaders = Shaders(game, stands);
        Check.True(shaders.Count >= stands.Length - Passes(camera).Length, $"{shaders.Count} shaders are on show");
        CheckNames(game, stands);
        foreach (var (name, shader) in shaders) Check.True(shader.Problem is null, $"{name} can be drawn: {shader.Problem}");
        Check.True(Said() == camera.Overview, "all of it is seen to begin with: " + Said());
        var overview = At(camera.Entity);
        game.Frames(FramesToArrive);
        game.Picture(pictures, "shaders");
        // Without pictures nothing has a size that the mouse could point into.
        if (pictures is not null) CheckMouse(game, camera, pictures);

        // Up each theme and down the next, so that every stand is gone to once.
        game.Press(Key.Right);
        for (var theme = 0; theme < Themes; theme++)
        {
            for (var step = 0; step < OfATheme; step++)
            {
                var row = theme % 2 == 0 ? step : OfATheme - 1 - step;
                var stand = stands[theme * OfATheme + row];
                Check.True(Said() == stand.Title && camera.Source.Entity.UiText().StartsWith(stand.Source, StringComparison.Ordinal), $"at {stand.Title}: {Said()}");
                game.Frames(FramesToArrive);
                game.Picture(pictures, $"shaders-{theme + 1}-{row + 1}");
                CheckPasses(game, camera, stand);
                CheckHand(game, stand);
                if (stand.Entity.GetScript<WrittenOrNodes>() is { } both) CheckNodes(game, camera, stand, both, pictures, $"shaders-{theme + 1}-{row + 1}-nodes");
                if (step < OfATheme - 1) game.Press(theme % 2 == 0 ? Key.Up : Key.Down);
            }
            game.Press(Key.Right);
        }
        Check.True(stands.Count(stand => stand.IsSeen) == 1, "one of them knows that it is looked at");

        CheckTold(game, world);
        CheckSharedPass(game, camera, stands);
        game.Press(Key.Space);
        game.Frames(FramesToArrive);
        Check.True(Said() == camera.Overview && Vector3.Distance(At(camera.Entity), overview) < 0.01f, "and all of it is seen again");
        Check.True(Passes(camera).All(strength => strength == 0), "with no pass over it");
        Check.True(Log.WarningCount == warnings, "and nothing was complained of");

        string Said() => camera.Title.Entity.UiText();
    }

    /// <summary>A graph's values are called as the written shader's are, or what the one is given would not reach the other.</summary>
    private static void CheckNames(PlayedGame game, Stand[] stands)
    {
        foreach (var stand in stands)
        {
            if (stand.Entity.GetScript<WrittenOrNodes>() is not { } both) continue;
            var (written, nodes) = (ValuesOf(both.Thing.Value.Material), ValuesOf(both.Nodes));
            Check.True(written.Order().SequenceEqual(nodes.Order()), $"{stand.Title} has the same values written and of nodes: {string.Join(", ", nodes)}");
        }

        List<string> ValuesOf(Handle<Material> material) => [.. game.Resources.Get(game.Resources.Get(material)!.Surface)!.Values.Select(value => value.Name)];
    }

    /// <summary>The mouse finds the stand it is over, the words tell of it, and a click goes there.</summary>
    private static void CheckMouse(PlayedGame game, TourCamera camera, string? pictures)
    {
        // Nearly in the middle the lanes part, so there the hand goes over the picture until it is at one.
        var size = game.State!.World.Module<Scene3D>().SeenSize;
        game.Point(size / 2);
        var step = size.X / 20;
        for (var across = 0f; across < size.X / 2 && camera.Title.Entity.UiText() == camera.Overview; across += step) game.Point(new Vector2(size.X / 2 + across, size.Y / 2));
        var said = camera.Title.Entity.UiText();
        Check.True(said != camera.Overview && camera.Seen is null, $"the mouse points at {said}");
        game.Frames(FramesToChange);
        game.Picture(pictures, "shaders-pointed");
        game.Button(KeyAction.Press);
        game.Button(KeyAction.Release);
        Check.True(camera.Seen?.Title == said, "and a click goes there");
        game.Frames(FramesToArrive);
        var before = Away();
        game.Wheel(2);
        game.Frames(FramesToArrive);
        var near = Away();
        // Pulled down and far aside, and as far off as can be: the room's walls and floor hold the camera.
        game.Wheel(-20);
        game.Button(KeyAction.Press);
        game.Point(size * new Vector2(0.98f, 0.02f));
        game.Button(KeyAction.Release);
        game.Frames(FramesToArrive);
        var place = At(camera.Entity);
        Check.True(near < before && Away() > near, $"the wheel brings it from {before:0.##} to {near:0.##} m, and back to {Away():0.##}");
        Check.True(Vector3.Distance(place, Vector3.Clamp(place, camera.RoomFrom, camera.RoomTo)) < 0.01f, $"and pulled aside the camera stays in the room, at {place}");

        float Away() => Vector3.Distance(At(camera.Entity), camera.Seen!.Entity.WorldPosition);
        game.Press(Key.Space);
        Check.True(camera.Seen is null, "and back");
        game.Frames(FramesToArrive);
    }

    /// <summary>What the player has in hand at a stand goes as far as the shader's file says, and rests where it is let go of.</summary>
    private static void CheckHand(PlayedGame game, Stand at)
    {
        var hand = at.Entity.GetScript<ValueByHand>() ?? throw new InvalidOperationException($"{at.Title} has nothing for the player's hand");
        var range = hand.Described?.Hints.Get<RangeAttribute>() ?? throw new InvalidOperationException($"{hand.Value} at {at.Title} has no range");
        var before = hand.Now;
        game.Hold(FramesToWatch, Key.E);
        var more = hand.Now;
        game.Hold(FramesToWatch * 2, Key.Q);
        var less = hand.Now;
        game.Frames(FramesToWatch);
        Check.True(more > before && less < more && more <= range.Maximum && less >= range.Minimum && hand.Now == less, $"{hand.Value} is pushed from {before:0.###} up to {more:0.###} and down to {less:0.###}, and rests there");
        hand.Give(before);
        game.Frames(FramesToChange);
    }

    /// <summary>A pass is over the picture at its own stand, as strong as can be in every frame, and nowhere else.</summary>
    private static void CheckPasses(PlayedGame game, TourCamera camera, Stand at)
    {
        var wanted = at.Entity.Scripts.OfType<PassWhileSeen>().Select(pass => pass.Which).ToArray();
        for (var frame = 0; frame < FramesToWatch; frame++)
        {
            var strengths = Passes(camera);
            for (var which = 0; which < strengths.Length; which++)
                if (strengths[which] != (wanted.Contains(which) ? 1 : 0)) throw new InvalidOperationException($"at {at.Title} pass {which} has a strength of {strengths[which]}");
            game.Frames(1);
        }
        if (wanted.Length > 0) Check.True(true, $"{at.Title} is over the whole picture");
    }

    /// <summary>As the guide has one try it: a second stand with the pass of a first one.</summary>
    private static void CheckSharedPass(PlayedGame game, TourCamera camera, Stand[] stands)
    {
        var (owner, other) = (stands.First(stand => stand.Title == "Ink"), stands.First(stand => stand.Title == "Meadow"));
        var which = owner.Entity.GetScript<PassWhileSeen>()!.Which;
        var second = other.Entity.AddScript(new PassWhileSeen { Passes = camera.Entity.Get<PicturePasses3D>(), Which = which });
        foreach (var stand in (Stand[])[owner, other, owner, other])
        {
            camera.See(stand);
            game.Frames(FramesToArrive);
            for (var frame = 0; frame < FramesToWatch; frame++)
            {
                if (Passes(camera)[which] != 1) throw new InvalidOperationException($"at {stand.Title} the pass has a strength of {Passes(camera)[which]}");
                game.Frames(1);
            }
        }
        Check.True(true, "two stands can share a pass");
        second.Remove();
        game.Frames(FramesToWatch);
        Check.True(Passes(camera)[which] == 0, "and one that is taken off takes the pass with it");
    }

    /// <summary>The key puts the same of nodes in the place of what is written, says so, and puts it back.</summary>
    private static void CheckNodes(PlayedGame game, TourCamera camera, Stand at, WrittenOrNodes both, string? pictures, string picture)
    {
        var written = both.Thing.Value.Material;
        game.Press(Key.G);
        Check.True(both.Thing.Value.Material == both.Nodes && camera.Source.Entity.UiText() == both.Told, $"{at.Title} is of nodes: {camera.Source.Entity.UiText()}");
        var (of, nodes) = (game.Resources.Get(written)!, game.Resources.Get(both.Nodes)!);
        Check.True(of.SurfaceValues.All(value => nodes.SurfaceValues.TryGetValue(value.Key, out var given) && given == value.Value), "and has the values the written one is given");
        game.Frames(FramesToChange);
        game.Picture(pictures, picture);
        game.Press(Key.G);
        Check.True(both.Thing.Value.Material == written && camera.Source.Entity.UiText() == at.Source, "and written again");
    }

    /// <summary>What the scripts tell the shaders is so: a value swings, the grass knows where the ball is, and the boat is on the water.</summary>
    private static void CheckTold(PlayedGame game, GameWorld world)
    {
        var swings = world.AllScripts<SwingValue>();
        var before = swings.Select(swing => Told(game, swing.Material, swing.Value).X).ToArray();
        var boat = world.FindScript<Floats>()!;
        var (boatBefore, lowest, highest) = (At(boat.Entity), float.MaxValue, float.MinValue);
        for (var frame = 0; frame < FramesToArrive; frame++)
        {
            game.Frames(1);
            var height = At(boat.Entity).Y;
            (lowest, highest) = (MathF.Min(lowest, height), MathF.Max(highest, height));
        }
        Check.True(swings.Select((swing, at) => Told(game, swing.Material, swing.Value).X != before[at]).All(isOther => isOther), $"{swings.Count} values swing");
        Check.True(swings.All(swing => Told(game, swing.Material, swing.Value).X is var value && value >= swing.Lowest && value <= swing.Highest), "between where they turn");
        foreach (var teller in world.AllScripts<TellsPlace>())
        {
            var told = game.Resources.Get(teller.Material) is { } worn ? worn.SurfaceValues[teller.Value] : game.Resources.Get(teller.Pass)!.ShaderValues[teller.Value];
            Check.True(Vector3.Distance(new(told.X, told.Y, told.Z), teller.Entity.WorldPosition) < 0.02f, $"{teller.Value} is where {teller.Entity.Name} is");
        }
        Check.True(highest - lowest is > 0.01f and < 0.2f && Vector3.Distance(At(boat.Entity), boatBefore) > 0.1f, $"the boat sails, and goes up and down by {highest - lowest:0.000} m");
    }

    private static Vector4 Told(PlayedGame game, Handle<Material> material, string value) => game.Resources.Get(material)!.SurfaceValues[value];

    /// <summary>The shaders written by hand that are on something in the hall, by the names of their files.</summary>
    private static Dictionary<string, SurfaceShader3D> Shaders(PlayedGame game, Stand[] stands)
    {
        var shaders = new Dictionary<string, SurfaceShader3D>();
        var left = new Stack<Entity>(stands.Select(stand => stand.Entity));
        while (left.TryPop(out var entity))
        {
            foreach (var child in entity.Children) left.Push(child);
            foreach (var worn in Worn(entity))
                if (game.Resources.Get(worn) is { Surface.IsNone: false } material && game.Resources.Get(material.Surface) is { } shader) shaders[shader.Name] = shader;
        }
        return shaders;
    }

    private static List<Handle<Material>> Worn(Entity entity)
    {
        var worn = new List<Handle<Material>>();
        if (entity.Has<Material3D>()) worn.Add(entity.Get<Material3D>().Value.Material);
        if (entity.Has<SurfaceMaterials3D>())
            foreach (var surface in entity.Get<SurfaceMaterials3D>().Value.Surfaces) worn.Add(surface.Material);
        return worn;
    }

    private static Stand[] StandsOf(TourCamera camera)
    {
        var stands = new List<Stand>();
        foreach (var lane in camera.Stands.Children)
            foreach (var child in lane.Children)
                if (child.GetScript<Stand>() is { } stand) stands.Add(stand);
        return [.. stands];
    }

    private static float[] Passes(TourCamera camera)
    {
        var passes = camera.Entity.Get<PicturePasses3D>().Value.Passes;
        var strengths = new float[5];
        for (var which = 0; which < strengths.Length; which++) strengths[which] = passes[which].Strength;
        return strengths;
    }

    private static string Plaque(Stand stand)
    {
        foreach (var part in stand.Entity.Children)
            foreach (var words in part.Children)
                if (words.Has<Text3D>()) return words.Text().ToString();
        return "";
    }

    private static Vector3 At(Entity entity) => entity.Get<Transform3D>().Value.Position;
}
