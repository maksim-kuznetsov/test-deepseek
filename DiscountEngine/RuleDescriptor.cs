namespace DiscountEngine;

public sealed record RuleDescriptor
{
    public string RuleId { get; }

    public string TypeKey { get; }

    public int Priority { get; }

    public string? PromoCode { get; }

    public string? ExclusiveGroup { get; }

    public IReadOnlyList<string> ConflictsWith { get; }

    public bool Enabled { get; }

    public DateTime? ValidFrom { get; }

    public DateTime? ValidTo { get; }

    public RuleConfig Config { get; }

    public RuleDescriptor(
        string ruleId,
        string typeKey,
        int priority,
        RuleConfig config,
        string? promoCode = null,
        string? exclusiveGroup = null,
        IEnumerable<string>? conflictsWith = null,
        bool enabled = true,
        DateTime? validFrom = null,
        DateTime? validTo = null)
    {
        RuleId = ruleId;
        TypeKey = typeKey;
        Priority = priority;
        Config = config;
        PromoCode = string.IsNullOrWhiteSpace(promoCode) ? null : promoCode.Trim();
        ExclusiveGroup = string.IsNullOrWhiteSpace(exclusiveGroup) ? null : exclusiveGroup.Trim();
        ConflictsWith = conflictsWith is null
            ? Array.Empty<string>()
            : Array.AsReadOnly(
                conflictsWith
                    .Where(conflict => !string.IsNullOrWhiteSpace(conflict))
                    .Select(conflict => conflict.Trim())
                    .Distinct(StringComparer.Ordinal)
                    .ToArray());
        Enabled = enabled;
        ValidFrom = validFrom.HasValue ? UtcDateTime.Normalize(validFrom.Value) : null;
        ValidTo = validTo.HasValue ? UtcDateTime.Normalize(validTo.Value) : null;
    }
}
