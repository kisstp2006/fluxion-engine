using Fluxion.Plugins.UI;

namespace {{Namespace}};

public sealed class MainState : GameState
{
    private readonly Order _order = new();
    private readonly List<Entity> _choices = [];
    private Entity _screen, _quantity, _gift, _review;
    private bool _reviewing;

    protected override void OnActivated()
    {
        Application.Window?.SetSizeLimits(600, 560);
        _screen = LoadScene(Application.MainScene!)[0];
        _quantity = _screen.FindDescendant("Quantity");
        _gift = _screen.FindDescendant("Gift");
        _review = _screen.FindDescendant("Review");
        _gift.SetUiText($"Gift wrapping     + ${_order.WrapPrice:N2}");
        _quantity.Connect((Entity _, in UiValueChanged _) => Refresh());
        _gift.Connect((Entity _, in UiToggled _) => Refresh());
        _review.Connect((Entity _, in UiPressed _) =>
        {
            _reviewing = !_reviewing;
            Refresh();
        });
        AddDeliveryOptions(_screen.FindDescendant("Choices"));
        Refresh();
    }

    // Dynamic children inherit the theme of the controls in scenes/main.json.
    private void AddDeliveryOptions(Entity row)
    {
        foreach (var delivery in Order.Options)
        {
            var fill = new Control { Width = ControlSize.Grow(), Height = ControlSize.Grow() };
            var choice = World.Spawn(fill, new Button(), new Focus());
            choice.SetParent(row);
            choice.SetUiText(delivery.Name);
            choice.Connect((Entity _, in UiPressed _) =>
            {
                _order.Shipping = delivery;
                Refresh();
            });
            _choices.Add(choice);
        }
    }

    private void Refresh()
    {
        ref var quantity = ref _quantity.Get<Slider>().Value;
        ref var gift = ref _gift.Get<CheckBox>().Value;
        _order.Quantity = (int)quantity.Value;
        _order.Gift = gift.Checked;
        quantity.Disabled = gift.Disabled = _reviewing;
        for (var i = 0; i < _choices.Count; i++)
        {
            ref var button = ref _choices[i].Get<Button>().Value;
            button.ButtonPressed = Order.Options[i] == _order.Shipping;
            button.Disabled = _reviewing;
        }

        Label("Heading", _reviewing ? "Review order" : "Order summary");
        Label("Status", $"Linen notebook    /    ${_order.UnitPrice:N2} each");
        Label("QuantityLabel", $"Quantity    {_order.Quantity}");
        Label("Items", $"Subtotal    ${_order.Subtotal:N2}");
        Label("Delivery", $"{_order.Shipping.Name}    ${_order.Shipping.Cost:N2}");
        Label("Cost", $"${_order.Total:N2}");
        _review.SetUiText(_reviewing ? "Edit order" : "Review order");
    }

    private void Label(string name, string text) => _screen.FindDescendant(name).SetUiText(text);
}
