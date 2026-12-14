namespace DiscountEngine;

public sealed class CartPercentRule : DiscountRuleBase
{
    private readonly decimal _percent;

    public CartPercentRule(RuleDescriptor descriptor) : base(descriptor)
    {
        if (descriptor.Config is not CartPercent config)
        {
            throw new ValidationException(
                $"Rule '{descriptor.RuleId}' requires a {nameof(CartPercent)} configuration.");
        }

        _percent = config.Percent;
    }

    public override DiscountProposal Propose(DiscountContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var allocations = new List<LineDiscount>();
        foreach (var line in context.PricingState.Lines)
        {
            if (line.Remaining <= 0m)
            {
                continue;
            }

            var amount = line.Remaining * _percent / 100m;
            if (amount > 0m)
            {
                allocations.Add(new LineDiscount(line.LineId, amount));
            }
        }

        return new DiscountProposal(Descriptor.RuleId, allocations);
    }
}

public sealed class FixedCartRule : DiscountRuleBase
{
    private readonly decimal _amount;
    private readonly decimal _minSubtotal;

    public FixedCartRule(RuleDescriptor descriptor) : base(descriptor)
    {
        if (descriptor.Config is not FixedCart config)
        {
            throw new ValidationException(
                $"Rule '{descriptor.RuleId}' requires a {nameof(FixedCart)} configuration.");
        }

        _amount = config.Amount;
        _minSubtotal = config.MinSubtotal;
    }

    public override DiscountProposal Propose(DiscountContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var state = context.PricingState;
        if (state.TotalGross < _minSubtotal || state.TotalRemaining <= 0m)
        {
            return new DiscountProposal(Descriptor.RuleId, Array.Empty<LineDiscount>());
        }

        var allocations = new List<LineDiscount>();
        foreach (var line in state.Lines)
        {
            if (line.Remaining <= 0m)
            {
                continue;
            }

            var amount = _amount * line.Remaining / state.TotalRemaining;
            allocations.Add(new LineDiscount(line.LineId, amount));
        }

        return new DiscountProposal(Descriptor.RuleId, allocations);
    }
}

public sealed class CategoryPercentRule : DiscountRuleBase
{
    private readonly string _categoryId;
    private readonly decimal _percent;

    public CategoryPercentRule(RuleDescriptor descriptor) : base(descriptor)
    {
        if (descriptor.Config is not CategoryPercent config)
        {
            throw new ValidationException(
                $"Rule '{descriptor.RuleId}' requires a {nameof(CategoryPercent)} configuration.");
        }

        _categoryId = config.CategoryId;
        _percent = config.Percent;
    }

    public override DiscountProposal Propose(DiscountContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var allocations = new List<LineDiscount>();
        foreach (var line in context.PricingState.Lines)
        {
            if (line.Remaining <= 0m ||
                !string.Equals(line.CategoryId, _categoryId, StringComparison.Ordinal))
            {
                continue;
            }

            var amount = line.Remaining * _percent / 100m;
            if (amount > 0m)
            {
                allocations.Add(new LineDiscount(line.LineId, amount));
            }
        }

        return new DiscountProposal(Descriptor.RuleId, allocations);
    }
}

public sealed class Buy3Pay2Rule : DiscountRuleBase
{
    private readonly string _productId;

    public Buy3Pay2Rule(RuleDescriptor descriptor) : base(descriptor)
    {
        if (descriptor.Config is not Buy3Pay2 config)
        {
            throw new ValidationException(
                $"Rule '{descriptor.RuleId}' requires a {nameof(Buy3Pay2)} configuration.");
        }

        _productId = config.ProductId;
    }

    public override DiscountProposal Propose(DiscountContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var lines = context.PricingState.Lines
            .Where(line =>
                line.Quantity > 0 &&
                line.Remaining > 0m &&
                string.Equals(line.ProductId, _productId, StringComparison.Ordinal))
            .OrderByDescending(line => line.Remaining / line.Quantity)
            .ThenBy(line => line.LineId, StringComparer.Ordinal)
            .ToList();

        var allocations = new List<LineDiscount>();
        long seenUnits = 0;

        foreach (var line in lines)
        {
            var currentUnitPrice = line.Remaining / line.Quantity;
            var offset = (int)(seenUnits % 3);
            var firstFreeIndex = (2 - offset + 3) % 3;
            var freeUnits = line.Quantity > firstFreeIndex
                ? (line.Quantity - 1 - firstFreeIndex) / 3 + 1
                : 0;

            if (freeUnits > 0)
            {
                var amount = currentUnitPrice * freeUnits;
                if (amount > 0m)
                {
                    allocations.Add(new LineDiscount(line.LineId, amount));
                }
            }

            seenUnits += line.Quantity;
        }

        return new DiscountProposal(Descriptor.RuleId, allocations);
    }
}
