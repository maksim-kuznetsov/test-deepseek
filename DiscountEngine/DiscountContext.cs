namespace DiscountEngine;

/// <summary>The immutable input of a single rule proposal.</summary>
public sealed record DiscountContext
{
    public Cart Cart { get; }

    public DateTime AsOf { get; }

    public PricingState PricingState { get; }

    public DiscountContext(Cart cart, DateTime asOf, PricingState pricingState)
    {
        Cart = cart;
        AsOf = asOf;
        PricingState = pricingState;
    }

    public DateTime AsOfUtc => AsOf;
}
