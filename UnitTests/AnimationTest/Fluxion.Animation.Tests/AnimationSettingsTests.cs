// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Animators;
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Application;
using Fluxion.Core.Spatial;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>What a project says of its animation reaches each world's, and a spring swings the same in steps of any
/// length.</summary>
internal static class AnimationSettingsTests
{
    /// <summary>How long a tail a metre long is watched, and how near two are that swing alike.</summary>
    private const float SwingSeconds = 1.5f, Alike = 0.03f;

    public static void Run()
    {
        AProjectSaysThem();
        SpringsSwingAlikeInStepsOfAnyLength();
    }

    private static void AProjectSaysThem()
    {
        var usual = Apps.QuarterSecondApp().World;
        Check(usual.ModuleOrAdd<AnimatorWorld>() is { FullRateDistance: 20, HalfRateDistance: 40 } && usual.ModuleOrAdd<AvatarWorld>().SpringStepsPerSecond == 60,
              "a project that says nothing has every frame to 20 m, every second to 40 m and sixty steps a second");
        var folder = Path.Combine(Apps.ProjectFolder, "says");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "project.fluxion"),
            """{ "fluxion_project": 2, "animation": { "full_rate_distance": 5, "half_rate_distance": 90, "spring_steps_per_second": 120 } }""");
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Animation"],
        });
        application.SetState(new Empty());
        var world = application.State!.World;
        Check(world.ModuleOrAdd<AnimatorWorld>() is { FullRateDistance: 5, HalfRateDistance: 90 } && world.ModuleOrAdd<AvatarWorld>().SpringStepsPerSecond == 120,
              "one that says them has its own in each world");
    }

    private static void SpringsSwingAlikeInStepsOfAnyLength()
    {
        // With as much drag as hair has, and with little: how far each hangs back as its root goes, then swings on.
        foreach (var drag in (float[])[0.4f, 0.1f])
        {
            var usual = Swung(drag, 60, 60);
            var swing = usual.Max(tail => MathF.Abs(tail.X));
            Check(swing > 0.2f, $"the tail swings: {swing}");
            foreach (var steps in (float[])[30, 120, 240])
            {
                var farthest = Farthest(usual, Swung(drag, steps, steps));
                Check(farthest < Alike, $"with {drag} drag in {steps} steps a second it swings as in sixty: {farthest} of {swing}");
            }
            var changed = Farthest(usual, Swung(drag, 60, 120));
            Check(changed < Alike, $"and it does not jump when they change on its way: {changed}");
        }

        static float Farthest(Vector3[] one, Vector3[] other) => one.Zip(other, Vector3.Distance).Max();
    }

    /// <summary>Where a tail a metre under its root is at each sixtieth of a second, as its root moves and stops.</summary>
    private static Vector3[] Swung(float drag, float stepsAtFirst, float stepsThen)
    {
        var (application, world) = Apps.QuarterSecondApp();
        var rig = new HumanoidRig();
        rig.Springs.Add(new Spring("Tail", [new SpringJoint(new BonePlace("Body", "Tail"), -Vector3.UnitY) { Stiffness = 0.5f, GravityPower = 0.1f, Drag = drag }]));
        var root = world.Spawn(new Transform3D(), Avatar3D.Of(application.Resources.Add("swinging.rig", rig)), new SpringBones3D());
        var body = world.Spawn(new Transform3D(), Skeleton3D.Of(application.Resources.Add("swinging.skeleton", new Skeleton([new Bone("Tail", -1)]))));
        body.SetParent(root);
        body.Name = "Body";
        world.Step();
        var avatars = world.ModuleOrAdd<AvatarWorld>();
        avatars.SpringStepsPerSecond = stepsAtFirst;
        var pose = world.ModuleOrAdd<SkeletonPoses>().Of(body.Id)!;
        const float FrameSeconds = 1f / 60, MovingSeconds = 0.5f, Speed = 1;
        var tails = new Vector3[(int)(SwingSeconds / FrameSeconds)];
        for (var frame = 0; frame < tails.Length; frame++)
        {
            if (frame * FrameSeconds < MovingSeconds) root.Get<Transform3D>().Value.Position.X += Speed * FrameSeconds;
            else avatars.SpringStepsPerSecond = stepsThen;
            avatars.Update(FrameSeconds);
            tails[frame] = Vector3.Transform(-Vector3.UnitY, pose.PlaceOf(0).Rotation);
        }
        return tails;
    }
}
