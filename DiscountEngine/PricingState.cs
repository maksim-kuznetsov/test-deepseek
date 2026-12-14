namespace DiscountEngine;

/// <summary>The remaining amount of a cart line at a particular point in the calculation.</summary>
public sealed record PricingLine
{
    public string LineId { get; }

    public string ProductId { get; }

    public string CategoryId { get; }

    public decimal UnitPrice { get; }

    public int Quantity { get; }

    public decimal Gross { get; }

    public decimal Remaining { get; }

    public PricingLine(
        string lineId,
        string productId,
        string categoryId,
        decimal unitPrice,
        int quantity,
        decimal gross,
        decimal remaining)
    {
        LineId = lineId;
        ProductId = productId;
        CategoryId = categoryId;
        UnitPrice = unitPrice;
        Quantity = quantity;
        Gross = gross;
        Remaining = remaining;
    }

    public decimal CurrentUnitPrice => Quantity > 0 ? Remaining / Quantity : 0m;
}

/// <summary>An immutable view of current line balances passed to rules.</summary>
public sealed class PricingState
{
    private readonly IReadOnlyList<PricingLine> _lines;
    private readonly Dictionary<string, PricingLine> _byId;

    public IReadOnlyList<PricingLine> Lines => _lines;

    public decimal TotalGross { get; }

    public decimal TotalRemaining { get; }

    public PricingState(IEnumerable<PricingLine> lines)
    {
        if (lines is null)
        {
            throw new ValidationException("Pricing lines are required.");
        }

        var lineList = lines.ToArray();
        var byId = new Dictionary<string, PricingLine>(StringComparer.Ordinal);

        foreach (var line in lineList)
        {
            if (line is null)
            {
                throw new ValidationException("A pricing line cannot be null.");
            }

            if (line.LineId is null)
            {
                throw new ValidationException("A pricing line must have a LineId.");
            }

            if (!byId.TryAdd(line.LineId, line))
            {
                throw new ValidationException($"Duplicate pricing line '{line.LineId}'.");
            }
        }

        _lines = Array.AsReadOnly(lineList);
        _byId = byId;
        TotalGross = lineList.Sum(line => line.Gross);
        TotalRemaining = lineList.Sum(line => line.Remaining);
    }

    public PricingLine? FindLine(string lineId)
    {
        if (lineId is null)
        {
            return null;
        }

        return _byId.GetValueOrDefault(lineId);
    }

    public bool TryGetLine(string lineId, out PricingLine? line)
    {
        if (lineId is null)
        {
            line = null;
            return false;
        }

        return _byId.TryGetValue(lineId, out line);
    }

    public decimal GetRemaining(string lineId)
    {
        var line = FindLine(lineId);
        if (line is null)
        {
            throw new KeyNotFoundException($"Unknown pricing line '{lineId}'.");
        }

        return line.Remaining;
    }

    internal PricingState WithDiscounts(IReadOnlyDictionary<string, decimal> discounts)
    {
        var updated = new PricingLine[_lines.Count];

        for (var index = 0; index < _lines.Count; index++)
        {
            var line = _lines[index];
            var discount = discounts.TryGetValue(line.LineId, out var value) ? value : 0m;
            updated[index] = new PricingLine(
                line.LineId,
                line.ProductId,
                line.CategoryId,
                line.UnitPrice,
                line.Quantity,
                line.Gross,
                line.Remaining - discount);
        }

        return new PricingState(updated);
    }
}
