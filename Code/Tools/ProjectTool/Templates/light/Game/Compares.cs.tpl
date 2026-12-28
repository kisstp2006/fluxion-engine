namespace {{Namespace}};

using Fluxion.Plugins.UI;
using Fluxion.Renderer3D;

/// <summary>Has the stand that is seen shown with what it is about and without it, one after the other by the action compare, and says which of the two it is.
/// The camera and the world look as that stand's <see cref="Comparison"/> says, and everywhere else as the scene has them.</summary>
public sealed class Compares : Script
{
    /// <summary>What the stands are below, in the scene's tree.</summary>
    public Entity Stands;
    /// <summary>What the world's light, air and glow are on.</summary>
    public Entity Surroundings;
    /// <summary>Where it is said which of the two is seen.</summary>
    public Component<Label> Words;

    private Loan[] _loans = [];
    private Comparison? _seen;

    protected override void OnStart() => _loans =
    [
        new Loan<Exposure3D>(Entity), new Loan<Lens3D>(Entity), new Loan<DepthOfField3D>(Entity), new Loan<MotionBlur3D>(Entity),
        new Loan<Environment3D>(Surroundings), new Loan<GlobalIllumination3D>(Surroundings),
    ];

    protected override void OnUpdate(float delta)
    {
        var seen = Seen();
        if (seen != _seen)
        {
            // What is left behind is as it was.
            _seen?.Show(true);
            _seen = seen;
        }
        else if (seen is not null && Input.Actions["compare"].JustPressed) seen.Show(!seen.IsWith);
        else return;

        foreach (var loan in _loans) loan.From(seen?.Look ?? default);
        Words.Entity.SetUiText(seen is null ? "" : $"{Input.Actions["compare"].Describe()}   {seen.Said}");
    }

    private Comparison? Seen()
    {
        foreach (var child in Stands.Children)
            if (child.GetScript<Stand>() is { IsSeen: true }) return child.GetScript<Comparison>();
        return null;
    }

    private abstract class Loan
    {
        public abstract void From(Entity look);
    }

    /// <summary>A part that a stand may lend to a thing, which else has its own, or none.</summary>
    private sealed class Loan<T>(Entity to) : Loan where T : unmanaged
    {
        private readonly T? _own = to.TryGet<T>(out var own) ? own.Value : null;

        public override void From(Entity look)
        {
            if (look.TryGet<T>(out var lent)) to.Add(lent.Value);
            else if (_own is { } own) to.Add(own);
            else to.Remove<T>();
        }
    }
}
