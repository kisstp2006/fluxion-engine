namespace {{Namespace}};

public sealed record Delivery(string Name, decimal Cost);

public sealed class Order
{
    public static readonly Delivery[] Options =
    [
        new("Pickup", 0m), new("Standard", 4.50m), new("Express", 9.50m),
    ];

    public Delivery Shipping = Options[1];
    public int Quantity;
    public bool Gift;
    public decimal UnitPrice = 12.50m;
    public decimal WrapPrice = 3m;
    public decimal Subtotal => UnitPrice * Quantity + (Gift ? WrapPrice : 0);
    public decimal Total => Subtotal + Shipping.Cost;
}
