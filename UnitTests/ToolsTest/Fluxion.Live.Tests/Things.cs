// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Diagnostics;

namespace Fluxion.Live.Tests;

/// <summary>What the worlds of these tests are made of.</summary>
[Component(Name = "Lantern", SnakeCaseFields = true)]
public struct Lantern
{
    public float Oil = 1;
    public Glow Glow = new() { Strength = 3, Reach = 7 };
    public float Farthest = float.PositiveInfinity;

    public Lantern() { }
}

public struct Glow
{
    public float Strength, Reach;
}

[Component(Name = "Weight", SnakeCaseFields = true)]
public struct Weight
{
    public int Grams;
}

/// <summary>What a plugin that is off would read.</summary>
public sealed class Tune;

[Component(Name = "MusicBox", SnakeCaseFields = true)]
public struct MusicBox
{
    public Core.Resources.Handle<Tune> Tune;
    public float Volume = 1;

    public MusicBox() { }
}

public sealed class Door : Script
{
    public int Keys = 2;
    public string Sign = "closed";
    public List<int> Codes = [1, 2, 3];
    private int _knocks;
    public string Visitor { get; private set; } = "";

    public void Knock(string visitor) => (_knocks, Visitor) = (_knocks + 1, visitor);
}

/// <summary>One that no scene could make.</summary>
public sealed class Hinge(float squeak) : Script
{
    public float Squeak = squeak;
}

public sealed class Turning : Script
{
    public float Turns;
    protected override void OnUpdate(float delta) => Turns += delta;
}

/// <summary>Tells what it is on, and breaks nothing.</summary>
public sealed class Telling : Script
{
    protected override void OnStart() => Log.Info("it turns", Entity);
}

/// <summary>Fails in its second frame.</summary>
public sealed class Breaking : Script
{
    private int _frames;
    protected override void OnUpdate(float delta)
    {
        if (_frames++ == 1) throw new InvalidOperationException("the clock is broken");
    }
}

internal static class Worlds
{
    /// <summary>A new thing with a name.</summary>
    public static Entity Named(this GameWorld world, string name)
    {
        var thing = world.Spawn();
        thing.Name = name;
        return thing;
    }
}
