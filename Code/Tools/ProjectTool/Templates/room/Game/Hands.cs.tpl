namespace {{Namespace}};

using System.ComponentModel;
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.UI;

/// <summary>Uses and carries what is looked at. It is on the eyes, beside the ray that says what is in reach.</summary>
public sealed class Hands : Script
{
    /// <summary>The words on the screen that say what can be done here.</summary>
    public Component<Label> Prompt;

    /// <summary>How far before the eyes something is held.</summary>
    [Category("Carrying"), Range(0.5, 3), Unit("m")] public float HoldAt = 1.25f;
    /// <summary>How firmly it is held: how much of the way to its place it goes in a second.</summary>
    [Category("Carrying"), Range(1, 30)] public float Firmness = 14;
    /// <summary>How fast it may be moved at the most.</summary>
    [Category("Carrying"), Range(1, 20), Unit("m/s")] public float MostSpeed = 7;
    /// <summary>How far from its place it slips out of the hands, as behind the edge of a door.</summary>
    [Category("Carrying"), Range(0.3, 3), Unit("m")] public float SlipsAt = 1.2f;
    /// <summary>How fast it flies when it is tossed.</summary>
    [Category("Carrying"), Range(0, 20), Unit("m/s")] public float TossSpeed = 5.5f;

    private Entity _held;
    private string _said = "";

    protected override void OnUpdate(float delta)
    {
        var (use, toss) = (Input.Actions["use"], Input.Actions["toss"]);
        if (_held.IsAlive)
        {
            Say($"{use.Describe()}   Put it down          {toss.Describe()}   Toss it");
            if (use.JustPressed) _held = default;
            else if (toss.JustPressed) Toss();
            return;
        }
        ref var ray = ref Entity.Get<RayCast3D>().Value;
        var seen = ray.Colliding ? new Entity(World, ray.Body) : default;
        if (seen.IsAlive && seen.GetScript<Usable>() is { Enabled: true } usable)
        {
            Say($"{use.Describe()}   {usable.Text}");
            if (use.JustPressed) usable.Use();
        }
        else if (seen.IsAlive && seen.GetScript<Carriable>() is { Enabled: true } thing)
        {
            Say($"{use.Describe()}   Pick up {thing.Name}");
            if (use.JustPressed) _held = seen;
        }
        else Say("");
    }

    protected override void OnFixedUpdate(float delta)
    {
        if (!_held.IsAlive) return;
        var eyes = InWorld(Entity);
        var way = eyes.Position + eyes.Forward * HoldAt - InWorld(_held).Position;
        if (way.Length() > SlipsAt)
        {
            _held = default;
            return;
        }
        ref var body = ref _held.Get<RigidBody3D>().Value;
        var speed = way * Firmness;
        body.LinearVelocity = speed.Length() > MostSpeed ? Vector3.Normalize(speed) * MostSpeed : speed;
        body.AngularVelocity *= MathF.Exp(-Firmness * delta);
    }

    private void Toss()
    {
        _held.Get<RigidBody3D>().Value.LinearVelocity = InWorld(Entity).Forward * TossSpeed;
        _held = default;
    }

    private Transform3D InWorld(Entity entity) =>
        World.Module<Transforms3D>().TryWorldTransform(entity.Id, out var placed) ? placed : new Transform3D();

    /// <summary>Lays the text out again only where it is another.</summary>
    private void Say(string text)
    {
        if (text == _said) return;
        _said = text;
        if (Prompt.Exists) Prompt.Entity.SetUiText(text);
    }
}
