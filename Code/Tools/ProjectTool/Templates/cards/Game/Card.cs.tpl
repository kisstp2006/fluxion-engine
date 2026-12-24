using Fluxion.Core.Messages;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>One card of the table. The board says when it turns.</summary>
public sealed class Card : Script
{
    /// <summary>The player chose it.</summary>
    [Message] public readonly record struct Chosen;

    /// <summary>It begins to turn.</summary>
    [Message] public readonly record struct Turned(bool IsOpen);

    /// <summary>What is seen of the card: a part of a sheet with all faces and the back.</summary>
    public Component<TextureRect> Picture;
    /// <summary>How many pictures the sheet has beside and below each other.</summary>
    public int PicturesAcross = 5, PicturesDown = 2;
    /// <summary>The number of the back on the sheet, counted from nought.</summary>
    public int BackPicture = 8;
    [Unit("s"), Range(0, 2)] public float TurnTime = 0.24f;

    /// <summary>The number of its picture on the sheet. Two cards of a pair have the same.</summary>
    [NonSerialized] public int Face;
    private float _width;
    /// <summary>How much of a turn is done, from nought to one.</summary>
    private float _turned = 1;

    public bool IsOpen { get; private set; }

    protected override void OnStart()
    {
        _width = Picture.Entity.Get<Control>().Value.Width.Value;
        Show();
    }

    /// <summary>What its button calls, by a connection in the card's scene.</summary>
    [Connectable] public void Choose() => Send(new Chosen());

    /// <summary>It gets narrow, shows its other side, and gets wide again.</summary>
    protected override void OnUpdate(float delta)
    {
        if (_turned >= 1) return;
        _turned = TurnTime > 0 ? Math.Min(_turned + delta / TurnTime, 1) : 1;
        if (_turned >= 0.5f) Show();
        Picture.Entity.Get<Control>().Value.Width.Value = _width * MathF.Abs(MathF.Cos(_turned * MathF.PI));
    }

    public void Turn(bool open)
    {
        if (open == IsOpen) return;
        // One that is turned back on its way goes back from where it is.
        (IsOpen, _turned) = (open, 1 - _turned);
        Send(new Turned(open));
    }

    private void Show()
    {
        var picture = IsOpen ? Face : BackPicture;
        var (column, row) = (picture % PicturesAcross, picture / PicturesAcross);
        Picture.Value.Region = Region.FromPixels(column, row, 1, 1, PicturesAcross, PicturesDown);
    }
}
