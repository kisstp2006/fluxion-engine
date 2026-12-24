namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Plugins.UI;

/// <summary>Fills in the order as the player uses the form, and shows what it comes to. In the scene, the form's slider, check box
/// and buttons are connected to the methods here.</summary>
public sealed class OrderForm : Script
{
    /// <summary>What is sold.</summary>
    [Category("Product")] public string Product = "Linen notebook";
    /// <summary>What one costs.</summary>
    [Category("Product"), Range(0, 100, Step = 0.5), Unit("$")] public float UnitPrice = 12.50f;
    /// <summary>What gift wrapping costs, for the whole order.</summary>
    [Category("Product"), Range(0, 100, Step = 0.5), Unit("$")] public float WrapPrice = 3;

    /// <summary>The slider of how many.</summary>
    [Category("Controls")] public Component<Slider> Quantity;
    /// <summary>The check box for gift wrapping.</summary>
    [Category("Controls")] public Component<CheckBox> Gift;
    /// <summary>The way of delivery that is chosen at first.</summary>
    [Category("Controls"), PointsAt(typeof(Delivery))] public Entity Shipping;
    /// <summary>The button that goes on to the review, and back.</summary>
    [Category("Controls")] public Component<Button> ReviewButton;

    [Category("Texts")] public Component<Label> Heading;
    /// <summary>What is sold, and for how much.</summary>
    [Category("Texts")] public Component<Label> Status;
    /// <summary>The text over the slider.</summary>
    [Category("Texts")] public Component<Label> QuantityLabel;
    /// <summary>What the items come to.</summary>
    [Category("Texts")] public Component<Label> Items;
    /// <summary>The way of delivery, and its cost.</summary>
    [Category("Texts")] public Component<Label> DeliveryLabel;
    /// <summary>What it all comes to.</summary>
    [Category("Texts")] public Component<Label> Cost;

    private readonly Order _order = new();
    private bool _isReviewing;

    protected override void OnStart()
    {
        _order.UnitPrice = (decimal)UnitPrice;
        _order.WrapPrice = (decimal)WrapPrice;
        _order.Quantity = (int)Quantity.Value.Value;
        _order.Gift = Gift.Value.Checked;
        Gift.Entity.SetUiText($"Gift wrapping     + ${_order.WrapPrice:N2}");
        Refresh();
    }

    [Connectable]
    public void SetQuantity(float quantity)
    {
        _order.Quantity = (int)quantity;
        Refresh();
    }

    [Connectable]
    public void SetGift(bool gift)
    {
        _order.Gift = gift;
        Refresh();
    }

    /// <summary>Takes the way of delivery of a button.</summary>
    [Connectable]
    public void Choose(Entity delivery)
    {
        Shipping = delivery;
        Refresh();
    }

    /// <summary>Goes on to the review, where nothing can be changed, or back to the form.</summary>
    [Connectable]
    public void Review()
    {
        _isReviewing = !_isReviewing;
        Refresh();
    }

    private void Refresh()
    {
        Quantity.Value.Disabled = Gift.Value.Disabled = _isReviewing;
        // However many ways of delivery the scene has.
        foreach (var delivery in World.AllScripts<Delivery>())
        {
            ref var button = ref delivery.Entity.Get<Button>().Value;
            button.Checked = delivery.Entity == Shipping;
            button.Disabled = _isReviewing;
        }
        var shipping = Shipping.GetScript<Delivery>();
        _order.DeliveryCost = (decimal)(shipping?.Cost ?? 0);

        Show(Heading, _isReviewing ? "Review order" : "Order summary");
        Show(Status, $"{Product}    /    ${_order.UnitPrice:N2} each");
        Show(QuantityLabel, $"Quantity    {_order.Quantity}");
        Show(Items, $"Subtotal    ${_order.Subtotal:N2}");
        Show(DeliveryLabel, $"{shipping?.Name}    ${_order.DeliveryCost:N2}");
        Show(Cost, $"${_order.Total:N2}");
        ReviewButton.Entity.SetUiText(_isReviewing ? "Edit order" : "Review order");
    }

    private static void Show(Component<Label> label, string text) => label.Entity.SetUiText(text);
}
