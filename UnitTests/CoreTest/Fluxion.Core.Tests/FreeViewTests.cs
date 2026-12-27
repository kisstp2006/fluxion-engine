// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Spatial;
using Fluxion.Platform;

internal static partial class Program
{
    /// <summary>Looks that a hand steers: what is under the pointer stays there, and what is turned about stays in the middle.</summary>
    private static void FreeLooks()
    {
        static bool Near(Vector3 one, Vector3 other) => Vector3.Distance(one, other) < 1e-3f;
        static bool Meets(Vector2 one, Vector2 other) => Vector2.Distance(one, other) < 1e-3f;

        var look = FreeView3D.From(Transform3D.At(1, 2, 3) with { Scale = new Vector3(4) }, 10);
        Check(look.Placed.Scale == Vector3.One && Near(look.Pivot, new(1, 2, -7)), $"it begins as a camera stands, without its size, and looks at what is before it: {look.Pivot}");
        var turned = look.TurnedAbout(new(120, 40));
        Check(Near(turned.Pivot, look.Pivot) && !Near(turned.Placed.Position, look.Placed.Position) && turned.Placed.Position.Y > look.Placed.Position.Y, "it goes round what it looks at, and up as the pointer goes down");
        Check(Near(look.Turned(new(120, 40)).Placed.Position, look.Placed.Position) && look.Turned(new(120, 0)).Placed.Forward.X > 0, "looking elsewhere it stays where it is, and looks right as the pointer goes right");
        var steep = look.Turned(new(0, -100000));
        Check(steep.Placed.Forward.Y is > 0.999f and < 1 && float.IsFinite(steep.TurnedAbout(new(10, 10)).Placed.Position.X), $"never quite straight up: {steep.Placed.Forward}");
        Check(Near(look.Slid(new(100, 0), 0.01f).Placed.Position, new(0, 2, 3)) && Near(look.Slid(new(0, 100), 0.01f).Placed.Position, new(1, 3, 3)), "slid it goes against the pointer, which holds the world");
        Check(MathF.Abs(look.PixelAtPivot(MathF.PI / 2, 200) - 0.1f) < 1e-4f, "a pixel is as long as what it looks at is far away");

        var picture = new Vector2(300, 200);
        Check(Near(look.Toward(picture / 2, picture, MathF.PI / 2), look.Placed.Forward) && Near(look.Toward(new(150, 0), picture, MathF.PI / 2), Vector3.Normalize(new(0, 1, -1))) && look.Toward(new(299, 100), picture, MathF.PI / 2).X > 0.8f,
            "the middle is straight ahead, the edge half the angle away, and the right to the right");
        var toward = Vector3.Normalize(new Vector3(0.5f, 0.25f, -1));
        var under = look.Placed.Position + toward * (look.Distance / -toward.Z);
        var nearer = look.Nearer(3, toward);
        Check(nearer.Distance < look.Distance && Near(Vector3.Normalize(under - nearer.Placed.Position), toward), "nearer, what is under the pointer is still there");
        for (var step = 0; step < 100; step++) nearer = nearer.Nearer(1, -Vector3.UnitZ);
        Check(nearer.Placed.Position.Z < look.Pivot.Z, $"and one gets on through what was looked at: {nearer.Placed.Position}");
        Check(look.Nearer(-1000, -Vector3.UnitZ) is { Distance: FreeView3D.MostDistance }, "but not away without end");
        Check(Near(look.Flown(new(2, 0, 0), 0.5f).Placed.Position, new(2, 2, 3)) && Near(look.Flown(new(0, 0, 2), 0.5f).Placed.Position, new(1, 2, 2)), "it flies to its right and ahead");
        var wide = look.ShowingHeight(20, MathF.PI / 2);
        Check(Near(wide.Pivot, look.Pivot) && MathF.Abs(wide.Distance - 10) < 1e-3f && MathF.Abs(look.ShowingHeight(4, MathF.PI / 2).Distance - 2) < 1e-3f, "for a camera without depth it stands as far away as shows as much");
        Check(FlightSpeed.After(FlightSpeed.First, 1) > FlightSpeed.First && FlightSpeed.After(1, 1000) == FlightSpeed.Most && FlightSpeed.After(1, -1000) == FlightSpeed.Least, "the wheel makes it faster and slower");

        var size = new Vector2(800, 600);
        foreach (var turn in (float[])[0, 0.7f])
        {
            var flat = new FreeView2D(new(100, 50), 2, turn);
            var (pointer, moved) = (new Vector2(650, 120), new Vector2(31, -17));
            Check(Meets(flat.PlaceAt(size / 2, size), flat.Middle), "in its middle is its middle");
            Check(Meets(flat.Slid(moved).PlaceAt(pointer + moved, size), flat.PlaceAt(pointer, size)), $"slid, the world goes with the pointer, turned by {turn} too");
            foreach (var steps in (float[])[1, -1, 7, 40])
                Check(Meets(flat.Nearer(steps, pointer, size).PlaceAt(pointer, size) / 1000, flat.PlaceAt(pointer, size) / 1000), $"{steps} steps nearer, what is under the pointer stays there");
        }
        Check(new FreeView2D(default, 1.75f).Nearer(1, default, size).Zoom == 2 && new FreeView2D(default, 2).Nearer(0.1f, default, size).Zoom > 2, "pixels become whole ones where they nearly are, and it gets on from there");
        Check(new FreeView2D(default).Nearer(1000, default, size).Zoom == FreeView2D.MostZoom && new FreeView2D(default).Nearer(-1000, default, size).Zoom == FreeView2D.LeastZoom, "neither larger nor smaller without end");
        Check(new FreeView2D(new(10.3f, 5.2f)).OnPixels(new(101, 100)).Middle == new Vector2(10.5f, 5), "pictures lie on whole pixels, also in one of an odd size");
    }

    /// <summary>A tool that works in the game's own picture has the mouse and the keys for itself for as long as it wants them.</summary>
    private static void InputLent()
    {
        using var application = new GameApplication(new GameApplicationOptions { Backend = Fluxion.Platform.Backend.None, UserRoot = TestUserFolder, ProjectRoot = NewFolder("lent-project") });
        var (heard, isOverTool, takes) = (new List<EventKind>(), false, true);
        application.AddEventListener((in Event _) => isOverTool);
        application.ToolInput = (in Event happened) =>
        {
            heard.Add(happened.Kind);
            return takes;
        };
        void Press(Key key) => application.Send(new Event { Kind = EventKind.Key, Key = new() { Key = key, VirtualKey = key, Action = KeyAction.Press } });

        takes = false;
        Press(Key.A);
        application.RunFrame();
        Check(heard is [EventKind.Key] && application.Input.Keyboard.IsDown(Key.A), "what a tool hears and does not take the game hears too");
        application.IsInputLent = takes = true;
        Check(!application.Input.Keyboard.IsDown(Key.A), "a game whose input is lent lets go of what is held down");
        Press(Key.B);
        application.Send(new Event { Kind = EventKind.Cursor, Cursor = new() { X = 12, Y = 8, Dx = 1 } });
        application.RunFrame();
        Check(heard.Count == 3 && !application.Input.Keyboard.IsDown(Key.B) && application.Input.Mouse.Position == new Vector2(12, 8) && application.Input.Mouse.Delta == default, "what a tool takes the game does not hear, but where the pointer is");
        isOverTool = true;
        Press(Key.C);
        application.RunFrame();
        Check(heard.Count == 3, "and what a window over the game took the tool does not");
        (isOverTool, application.IsInputLent, application.ToolInput) = (false, false, null);
        Press(Key.D);
        application.RunFrame();
        Check(application.Input.Keyboard.IsDown(Key.D), "given back, the game hears all again");
    }
}
