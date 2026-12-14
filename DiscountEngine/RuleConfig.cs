namespace DiscountEngine;

/// <summary>Base type for the immutable parameters of a discount rule type.</summary>
public abstract record RuleConfig
{
    /// <summary>The registry key used to create a rule for this configuration.</summary>
    public abstract string TypeKey { get; }

    /// <summary>When set, the rule is only compatible with a cart in this currency.</summary>
    public virtual Currency? RequiredCurrency => null;

    /// <summary>Whether the rule must be selected with a promotional code.</summary>
    public virtual bool RequiresPromoCode => false;

    /// <summary>Validates parameters when a rule snapshot is created.</summary>
    public virtual void Validate()
    {
    }
}

public sealed record CartPercent : RuleConfig
{
    public const string TypeKeyValue = "CartPercent";

    public decimal Percent { get; }

    public CartPercent(decimal percent)
    {
        Percent = percent;
    }

    public override string TypeKey => TypeKeyValue;

    public override bool RequiresPromoCode => true;

    public override void Validate()
    {
        if (Percent is < 0m or > 100m)
        {
            throw new ValidationException("CartPercent.Percent must be between 0 and 100.");
        }
    }
}

public sealed record FixedCart : RuleConfig
{
    public const string TypeKeyValue = "FixedCart";

    public decimal Amount { get; }

    public Currency Currency { get; }

    public decimal MinSubtotal { get; }

    public FixedCart(decimal amount, Currency currency, decimal minSubtotal = 0m)
    {
        Amount = amount;
        Currency = currency;
        MinSubtotal = minSubtotal;
    }

    public override string TypeKey => TypeKeyValue;

    public override Currency? RequiredCurrency => Currency;

    public override bool RequiresPromoCode => true;

    public override void Validate()
    {
        if (Amount <= 0m)
        {
            throw new ValidationException("FixedCart.Amount must be greater than zero.");
        }

        if (MinSubtotal < 0m)
        {
            throw new ValidationException("FixedCart.MinSubtotal cannot be negative.");
        }

        var currency = Currency;
        if (currency is null)
        {
            throw new ValidationException("FixedCart.Currency is required.");
        }

        if (!currency.IsAligned(Amount))
        {
            throw new ValidationException("FixedCart.Amount must be a multiple of the currency minor unit.");
        }

        if (!currency.IsAligned(MinSubtotal))
        {
            throw new ValidationException("FixedCart.MinSubtotal must be a multiple of the currency minor unit.");
        }
    }
}

public sealed record CategoryPercent : RuleConfig
{
    public const string TypeKeyValue = "CategoryPercent";

    public string CategoryId { get; }

    public decimal Percent { get; }

    public CategoryPercent(string categoryId, decimal percent)
    {
        CategoryId = categoryId;
        Percent = percent;
    }

    public override string TypeKey => TypeKeyValue;

    public override void Validate()
    {
        if (string.IsNullOrWhiteSpace(CategoryId))
        {
            throw new ValidationException("CategoryPercent.CategoryId is required.");
        }

        if (Percent is < 0m or > 100m)
        {
            throw new ValidationException("CategoryPercent.Percent must be between 0 and 100.");
        }
    }
}

public sealed record Buy3Pay2 : RuleConfig
{
    public const string TypeKeyValue = "Buy3Pay2";

    public string ProductId { get; }

    public Buy3Pay2(string productId)
    {
        ProductId = productId;
    }

    public override string TypeKey => TypeKeyValue;

    public override void Validate()
    {
        if (string.IsNullOrWhiteSpace(ProductId))
        {
            throw new ValidationException("Buy3Pay2.ProductId is required.");
        }
    }
}
