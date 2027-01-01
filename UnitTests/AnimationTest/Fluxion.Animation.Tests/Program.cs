// SPDX-License-Identifier: MIT OR Apache-2.0
// Work shared out over the pool's threads. Animation as a library: tracks sampled between their keys by their curves, .anim libraries read and written back,
// curves drawn by handles, tracks thinned and made of few keys, blend spaces weighed, a person's bones fitted to an avatar, an avatar's look, expressions and spring
// bones. Then through a whole application with no window, a quarter of a second a frame: players that play, loop,
// queue, seek, play backwards and fade, on properties, skeleton bones and morphs; blend spaces and layers with masks;
// tweens; animated sprites; and, where the machine has them, a VRM avatar and an FBX character playing their own clips.
using Fluxion.Animation.Tests;

JobsTests.Run();
ClipTests.Run();
HandleTests.Run();
FieldTests.Run();
PersonTests.Run();
PlayerTests.Run();
RigTests.Run();
LimbTests.Run();
TweenTests.Run();
SpriteTests.Run();
PauseTests.Run();
ReadAgainTests.Run();
ReductionTests.Run();
AnimatorTests.Run();
AnimatorLiveTests.Run();
AnimatorPersonTests.Run();
AnimatorCharacterTests.Run();
ModelTests.Run();
AvatarFileTests.Run();
AnimationSettingsTests.Run();
Console.WriteLine($"animation: {Checks.Count} checks passed");
Apps.CleanUp();
