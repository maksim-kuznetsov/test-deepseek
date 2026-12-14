namespace DiscountEngine;

public sealed record LineAllocation
{
    public string RuleId { get; }

    public decimal Amount { get; }

    public LineAllocation(string ruleId, decimal amount)
    {
        RuleId = ruleId;
        Amount = amount;
    }
}

public sealed record LineResult
{
    public string LineId { get; }

    public decimal Gross { get; }

    public decimal Discount { get; }

    public decimal Net { get; }

    public IReadOnlyList<LineAllocation> Allocations { get; }

    public LineResult(
        string lineId,
        decimal gross,
        decimal discount,
        decimal net,
        IReadOnlyList<LineAllocation> allocations)
    {
        LineId = lineId;
        Gross = gross;
        Discount = discount;
        Net = net;
        Allocations = allocations;
    }
}

public sealed record AppliedRuleResult
{
    public string RuleId { get; }

    public int Order { get; }

    public decimal Requested { get; }

    public decimal Applied { get; }

    public IReadOnlyList<LineDiscount> Allocations { get; }

    public AppliedRuleResult(
        string ruleId,
        int order,
        decimal requested,
        decimal applied,
        IReadOnlyList<LineDiscount> allocations)
    {
        RuleId = ruleId;
        Order = order;
        Requested = requested;
        Applied = applied;
        Allocations = allocations;
    }
}

public sealed record RejectedRule
{
    public string RuleId { get; }

    public string ReasonCode { get; }

    public RejectedRule(string ruleId, string reasonCode)
    {
        RuleId = ruleId;
        ReasonCode = reasonCode;
    }
}

public sealed record Diagnostic
{
    public string Code { get; }

    public string? RuleId { get; }

    public string? LineId { get; }

    public string Message { get; }

    public Diagnostic(string code, string? ruleId, string? lineId, string message)
    {
        Code = code;
        RuleId = ruleId;
        LineId = lineId;
        Message = message;
    }
}

public sealed record CalculationResult
{
    public Currency Currency { get; }

    public IReadOnlyList<LineResult> Lines { get; }

    public IReadOnlyList<AppliedRuleResult> AppliedRules { get; }

    public IReadOnlyList<RejectedRule> RejectedRules { get; }

    public IReadOnlyList<Diagnostic> Diagnostics { get; }

    public decimal GrossTotal { get; }

    public decimal DiscountTotal { get; }

    public decimal PayableTotal { get; }

    public long RuleSetVersion { get; }

    public DateTime CalculatedAtUtc { get; }

    public CalculationResult(
        Currency currency,
        IReadOnlyList<LineResult> lines,
        IReadOnlyList<AppliedRuleResult> appliedRules,
        IReadOnlyList<RejectedRule> rejectedRules,
        IReadOnlyList<Diagnostic> diagnostics,
        decimal grossTotal,
        decimal discountTotal,
        decimal payableTotal,
        long ruleSetVersion,
        DateTime calculatedAtUtc)
    {
        Currency = currency;
        Lines = lines;
        AppliedRules = appliedRules;
        RejectedRules = rejectedRules;
        Diagnostics = diagnostics;
        GrossTotal = grossTotal;
        DiscountTotal = discountTotal;
        PayableTotal = payableTotal;
        RuleSetVersion = ruleSetVersion;
        CalculatedAtUtc = calculatedAtUtc;
    }
}
