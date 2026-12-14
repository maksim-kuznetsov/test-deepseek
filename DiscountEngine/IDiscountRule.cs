namespace DiscountEngine;

public interface IDiscountRule
{
    RuleDescriptor Descriptor { get; }

    DiscountProposal Propose(DiscountContext context);
}

/// <summary>Convenience base class for rules bound to a snapshot descriptor.</summary>
public abstract class DiscountRuleBase : IDiscountRule
{
    protected DiscountRuleBase(RuleDescriptor descriptor)
    {
        Descriptor = descriptor ?? throw new RuleContractException("A rule requires a descriptor.");
    }

    public RuleDescriptor Descriptor { get; }

    public abstract DiscountProposal Propose(DiscountContext context);
}
