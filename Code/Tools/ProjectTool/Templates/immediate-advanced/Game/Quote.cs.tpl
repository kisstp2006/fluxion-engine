namespace {{Namespace}};

public sealed class Quote
{
    public int Hours = 16;
    public int Rate = 65;
    public int Discount = 10;

    public decimal Subtotal => (decimal)Hours * Rate;
    public decimal Savings => Subtotal * Discount / 100;
    public decimal Total => Subtotal - Savings;
    public string Summary => $"{Hours} hours at ${Rate}/hour, {Discount}% discount. Total USD ${Total:N2}";

    public void Validate()
    {
        Hours = Math.Max(0, Hours);
        Rate = Math.Max(0, Rate);
        Discount = Math.Clamp(Discount, 0, 100);
    }
}
