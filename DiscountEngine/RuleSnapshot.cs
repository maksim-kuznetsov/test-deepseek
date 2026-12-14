namespace DiscountEngine;

/// <summary>An immutable, validated view of all rules available for a calculation.</summary>
public sealed record RuleSnapshot
{
    public long Version { get; }

    public IReadOnlyList<RuleDescriptor> Rules { get; }

    public RuleSnapshot(long version, IEnumerable<RuleDescriptor> rules)
    {
        Version = version;

        if (rules is null)
        {
            throw new ValidationException("The rule list is required.");
        }

        var ruleList = rules.ToArray();
        var byId = new Dictionary<string, RuleDescriptor>(StringComparer.Ordinal);

        foreach (var rule in ruleList)
        {
            if (rule is null)
            {
                throw new ValidationException("A rule descriptor cannot be null.");
            }

            ValidateRule(rule);

            if (!byId.TryAdd(rule.RuleId, rule))
            {
                throw new ValidationException($"Duplicate RuleId '{rule.RuleId}'.");
            }
        }

        foreach (var rule in ruleList)
        {
            foreach (var conflict in rule.ConflictsWith)
            {
                if (string.Equals(conflict, rule.RuleId, StringComparison.Ordinal))
                {
                    throw new ValidationException($"Rule '{rule.RuleId}' cannot conflict with itself.");
                }

                if (!byId.ContainsKey(conflict))
                {
                    throw new ValidationException(
                        $"Rule '{rule.RuleId}' conflicts with unknown rule '{conflict}'.");
                }
            }
        }

        Rules = Array.AsReadOnly(ruleList);
    }

    private static void ValidateRule(RuleDescriptor rule)
    {
        if (string.IsNullOrWhiteSpace(rule.RuleId))
        {
            throw new ValidationException("RuleId is required.");
        }

        if (string.IsNullOrWhiteSpace(rule.TypeKey))
        {
            throw new ValidationException($"Rule '{rule.RuleId}' must have a TypeKey.");
        }

        var config = rule.Config;
        if (config is null)
        {
            throw new ValidationException($"Rule '{rule.RuleId}' must have a configuration.");
        }

        if (!string.Equals(rule.TypeKey, config.TypeKey, StringComparison.Ordinal))
        {
            throw new ValidationException(
                $"Rule '{rule.RuleId}' has TypeKey '{rule.TypeKey}' but its configuration declares '{config.TypeKey}'.");
        }

        if (config.RequiresPromoCode && rule.PromoCode is null)
        {
            throw new ValidationException(
                $"Rule '{rule.RuleId}' of type '{rule.TypeKey}' requires a promotional code.");
        }

        if (rule.ValidFrom.HasValue && rule.ValidTo.HasValue && rule.ValidFrom.Value >= rule.ValidTo.Value)
        {
            throw new ValidationException(
                $"Rule '{rule.RuleId}' must have ValidFrom earlier than ValidTo.");
        }

        config.Validate();
    }
}
