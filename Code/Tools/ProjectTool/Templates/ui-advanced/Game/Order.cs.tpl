namespace {{Namespace}};

/// <summary>What is ordered, and what it comes to. No script: it knows nothing of the screen, and money is counted in
/// <c>decimal</c>, which has no rounding faults.</summary>
public sealed class Order
{
    public decimal UnitPrice, WrapPrice, DeliveryCost;
    public int Quantity;
    public bool Gift;
    public decimal Subtotal => UnitPrice * Quantity + (Gift ? WrapPrice : 0);
    public decimal Total => Subtotal + DeliveryCost;
}
