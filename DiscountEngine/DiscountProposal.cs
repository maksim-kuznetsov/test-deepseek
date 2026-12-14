namespace DiscountEngine;

public sealed record LineDiscount
{
    public string LineId { get; }

    public decimal Amount { get; }

    public LineDiscount(string lineId, decimal amount)
    {
        LineId = lineId;
        Amount = amount;
    }
}

/// <summary>An unrounded discount request produced by a rule.</summary>
public sealed record DiscountProposal
{
    public string RuleId { get; }

    public IReadOnlyList<LineDiscount> Allocations { get; }

    public DiscountProposal(string ruleId, IReadOnlyList<LineDiscount> allocations)
    {
        if (allocations is null)
        {
            throw new RuleContractException("A discount proposal must contain an allocation list.");
        }

        RuleId = ruleId;
        Allocations = Array.AsReadOnly(allocations.ToArray());
    }
}
