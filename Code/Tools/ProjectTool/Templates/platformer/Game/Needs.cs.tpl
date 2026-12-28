using Fluxion.Core.Diagnostics;

namespace {{Namespace}};

/// <summary>Finds for a script the other one of the scene that it cannot do without: <c>_ground = this.Need&lt;Ground&gt;();</c></summary>
public static class Needs
{
    /// <summary>Where there is none, as in the scene of a single beetle, the script that asks rests, and the log says so.</summary>
    public static TScript Need<TScript>(this Script script) where TScript : Script
    {
        if (script.World.FindScript<TScript>() is { } found) return found;
        script.Enabled = false;
        Log.Warning($"The {script.GetType().Name} of {script.Entity.Name} rests: there is no {typeof(TScript).Name} in this scene. Play scenes/main.json.", script.Entity);
        return null!;
    }
}
