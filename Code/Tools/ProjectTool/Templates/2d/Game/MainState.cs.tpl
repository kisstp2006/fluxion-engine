namespace {{Namespace}};

using System;
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Renderer2D;
using Gameplay;

public sealed class MainState : GameState
{
    private static readonly AxisBinding Horizontal = AxisBinding.Keys(Key.A, Key.D).OrKeys(Key.Left, Key.Right).WithPadX();
    private static readonly AxisBinding Vertical = AxisBinding.Keys(Key.W, Key.S).OrKeys(Key.Up, Key.Down).WithPadY();

    private Flight _flight = new();
    private Entity _balloon, _hint;
    private Entity[] _stars = [];
    private TextureId _valleyArt, _balloonArt, _starArt;

    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);

        var view = World.Module<Scene2D>();
        view.ClearColor = Color.Hex(0x171731);
        _valleyArt = view.Textures.Load(Application.Files, GameAssets.Assets.Valley.ToString());
        _balloonArt = view.Textures.Load(Application.Files, GameAssets.Assets.Balloon.ToString());
        _starArt = view.Textures.Load(Application.Files, GameAssets.Assets.Star.ToString());

        var center = Transform2D.At(Flight.Width / 2, Flight.Height / 2);
        World.Spawn(center, Camera2D.Fitting(Flight.Width, Flight.Height));
        World.Spawn(center, new Sprite2D { Texture = _valleyArt, Width = Flight.Width, Height = Flight.Height, SortLayer = -1 });
        _balloon = World.Spawn(new Transform2D(), new Sprite2D { Texture = _balloonArt, Width = 78, Height = 99, SortLayer = 1 });

        _stars = new Entity[_flight.StarCount];
        for (var i = 0; i < _stars.Length; i++)
        {
            var star = new Sprite2D { Texture = _starArt, Width = 64, Height = 64 };
            _stars[i] = World.Spawn(new Transform2D(), star);
            World.Spawn(Slot(i), star with { Tint = Color.Hexa(0xA7A9F567) });
        }

        _hint = World.Spawn(Transform2D.At(Flight.Width / 2, Flight.Height - 39).Scaled(0.5f),
            new Text2D { Alignment = TextAlignment.Center, Color = Color.Hex(0xFFF2DA), Size = 34, SortLayer = 2 });
    }

    private Transform2D Slot(int index) =>
        Transform2D.At(Flight.Width / 2 + (index - (_stars.Length - 1) / 2f) * 32, 32).Scaled(0.64f);

    protected override void ProcessInput()
    {
        var input = Application.Input;
        if (input.Keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
        if (input.Keyboard.JustPressed(Key.R)) _flight = new Flight();

        var time = (float)World.Time.Elapsed;
        _flight.Update(new Vector2(input.AxisOf(Horizontal), input.AxisOf(Vertical)), World.Time.Delta, time);
        ref var balloon = ref _balloon.Get<Transform2D>().Value;
        balloon.Position = _flight.Balloon;
        balloon.Rotation = _flight.Velocity.X * 0.00055f + 0.025f * MathF.Sin(time);

        // A collected star flies to its slot instead of disappearing.
        for (var i = 0; i < _stars.Length; i++)
        {
            ref var star = ref _stars[i].Get<Transform2D>().Value;
            if (_flight.Collected(i))
            {
                var target = Slot(i);
                star.Position = Vector2.Lerp(star.Position, target.Position, 1 - MathF.Exp(-12 * World.Time.Delta));
                star.ScaleX = star.ScaleY = target.ScaleX;
            }
            else
            {
                star.Position = _flight.Star(i, time);
                star.ScaleX = star.ScaleY = 1 + 0.09f * MathF.Sin(3 * time + i);
            }
        }
        _hint.SetText(_flight.Score == _flight.StarCount
            ? "All stars collected!     Press R to fly again"
            : "Collect the stars     •     WASD or arrows to fly     •     R to restart");
    }

    protected override void OnDeactivated()
    {
        var textures = World.Module<Scene2D>().Textures;
        textures.Release(_valleyArt);
        textures.Release(_balloonArt);
        textures.Release(_starArt);
    }
}
