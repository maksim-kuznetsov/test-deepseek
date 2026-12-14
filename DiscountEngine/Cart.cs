namespace DiscountEngine;

public sealed record CartItem
{
    public string LineId { get; }

    public string ProductId { get; }

    public string CategoryId { get; }

    public decimal UnitPrice { get; }

    public int Quantity { get; }

    public CartItem(string lineId, string productId, string categoryId, decimal unitPrice, int quantity)
    {
        LineId = lineId;
        ProductId = productId;
        CategoryId = categoryId;
        UnitPrice = unitPrice;
        Quantity = quantity;
    }

    public decimal Gross => UnitPrice * Quantity;
}

public sealed record Cart
{
    public string CartId { get; }

    public Currency Currency { get; }

    public IReadOnlyList<CartItem> Items { get; }

    public IReadOnlyList<string> AppliedPromoCodes { get; }

    public Cart(
        string cartId,
        Currency currency,
        IReadOnlyList<CartItem> items,
        IReadOnlyList<string>? appliedPromoCodes = null)
    {
        CartId = cartId;
        Currency = currency;
        Items = items is null
            ? Array.Empty<CartItem>()
            : Array.AsReadOnly(items.ToArray());
        AppliedPromoCodes = appliedPromoCodes is null
            ? Array.Empty<string>()
            : Array.AsReadOnly(appliedPromoCodes.ToArray());
    }
}
