// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Scenes;

/// <summary>Takes in what a scene on its way needs before it opens - its meshes and pictures onto the graphics card, say -
/// a little a frame, so that the first frame of the scene does not stand still for all of it. Added to
/// <see cref="Application.GameApplication.SceneReadiers"/>.</summary>
public interface ISceneReadier
{
    /// <summary>Called on the game's thread each frame while <paramref name="scene"/> is on its way: takes in more of what
    /// has been read of it, for about <paramref name="time"/>, and says how much of that is in, nought to one. The scene
    /// opens once its files are read and every readier says one.</summary>
    float Ready(SceneContents scene, TimeSpan time);

    /// <summary>Makes, before it returns, all that the scene just drawn is drawn with here and on computers of another kind, for an
    /// export to keep it (<see cref="Application.GameApplicationOptions.MakeAheadFolder"/>). It takes as long as it takes.</summary>
    void MakeAhead() { }
}
