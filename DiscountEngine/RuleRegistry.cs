namespace DiscountEngine;

public interface IDiscountRuleFactory
{
    string TypeKey { get; }

    IDiscountRule Create(RuleConfig config);
}

/// <summary>
/// Optional richer factory contract. Factories that implement it receive the complete bound descriptor.
/// Factories that implement only <see cref="IDiscountRuleFactory"/> are still supported through an adapter.
/// </summary>
public interface IRuleDescriptorFactory : IDiscountRuleFactory
{
    IDiscountRule Create(RuleDescriptor descriptor);
}

public abstract class DiscountRuleFactory<TConfig> : IRuleDescriptorFactory
    where TConfig : RuleConfig
{
    public abstract string TypeKey { get; }

    public IDiscountRule Create(RuleConfig config)
    {
        if (config is not TConfig typedConfig)
        {
            throw new ValidationException(
                $"Factory '{TypeKey}' cannot create a rule from this configuration type.");
        }

        var descriptor = new RuleDescriptor(TypeKey, TypeKey, 0, typedConfig);
        return CreateRule(descriptor, typedConfig);
    }

    public IDiscountRule Create(RuleDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        if (!string.Equals(descriptor.TypeKey, TypeKey, StringComparison.Ordinal))
        {
            throw new ValidationException(
                $"Factory '{TypeKey}' cannot create a rule of type '{descriptor.TypeKey}'.");
        }

        if (descriptor.Config is not TConfig typedConfig)
        {
            throw new ValidationException(
                $"Rule '{descriptor.RuleId}' has a configuration that is not valid for factory '{TypeKey}'.");
        }

        return CreateRule(descriptor, typedConfig);
    }

    protected abstract IDiscountRule CreateRule(RuleDescriptor descriptor, TConfig config);
}

public sealed class CartPercentRuleFactory : DiscountRuleFactory<CartPercent>
{
    public override string TypeKey => CartPercent.TypeKeyValue;

    protected override IDiscountRule CreateRule(RuleDescriptor descriptor, CartPercent config)
    {
        return new CartPercentRule(descriptor);
    }
}

public sealed class FixedCartRuleFactory : DiscountRuleFactory<FixedCart>
{
    public override string TypeKey => FixedCart.TypeKeyValue;

    protected override IDiscountRule CreateRule(RuleDescriptor descriptor, FixedCart config)
    {
        return new FixedCartRule(descriptor);
    }
}

public sealed class CategoryPercentRuleFactory : DiscountRuleFactory<CategoryPercent>
{
    public override string TypeKey => CategoryPercent.TypeKeyValue;

    protected override IDiscountRule CreateRule(RuleDescriptor descriptor, CategoryPercent config)
    {
        return new CategoryPercentRule(descriptor);
    }
}

public sealed class Buy3Pay2RuleFactory : DiscountRuleFactory<Buy3Pay2>
{
    public override string TypeKey => Buy3Pay2.TypeKeyValue;

    protected override IDiscountRule CreateRule(RuleDescriptor descriptor, Buy3Pay2 config)
    {
        return new Buy3Pay2Rule(descriptor);
    }
}

/// <summary>A registry of rule factories keyed by <see cref="IDiscountRuleFactory.TypeKey"/>.</summary>
public sealed class RuleRegistry
{
    private readonly Dictionary<string, IDiscountRuleFactory> _factories =
        new(StringComparer.Ordinal);

    public RuleRegistry() : this(includeBuiltInRules: true)
    {
    }

    public RuleRegistry(bool includeBuiltInRules)
    {
        if (includeBuiltInRules)
        {
            Register(new CartPercentRuleFactory());
            Register(new FixedCartRuleFactory());
            Register(new CategoryPercentRuleFactory());
            Register(new Buy3Pay2RuleFactory());
        }
    }

    public static RuleRegistry CreateDefault() => new();

    public static RuleRegistry CreateEmpty() => new(includeBuiltInRules: false);

    public IReadOnlyList<string> RegisteredTypeKeys =>
        _factories.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray();

    public void Register(IDiscountRuleFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        if (string.IsNullOrWhiteSpace(factory.TypeKey))
        {
            throw new ValidationException("A rule factory must have a TypeKey.");
        }

        _factories[factory.TypeKey] = factory;
    }

    public bool Unregister(string typeKey)
    {
        if (string.IsNullOrWhiteSpace(typeKey))
        {
            return false;
        }

        return _factories.Remove(typeKey);
    }

    public bool TryGetFactory(string typeKey, out IDiscountRuleFactory? factory)
    {
        if (string.IsNullOrWhiteSpace(typeKey))
        {
            factory = null;
            return false;
        }

        return _factories.TryGetValue(typeKey, out factory);
    }

    public IDiscountRuleFactory GetFactory(string typeKey)
    {
        if (!TryGetFactory(typeKey, out var factory) || factory is null)
        {
            throw new ValidationException($"No rule factory is registered for type '{typeKey}'.");
        }

        return factory;
    }

    public IDiscountRule CreateRule(RuleDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        if (descriptor.Config is null)
        {
            throw new ValidationException($"Rule '{descriptor.RuleId}' has no configuration.");
        }

        var factory = GetFactory(descriptor.TypeKey);
        IDiscountRule? rule;

        if (factory is IRuleDescriptorFactory descriptorFactory)
        {
            rule = descriptorFactory.Create(descriptor);
        }
        else
        {
            var prototype = factory.Create(descriptor.Config);
            rule = prototype is null ? null : new BoundDiscountRule(descriptor, prototype);
        }

        if (rule is null)
        {
            throw new RuleContractException(
                $"Factory '{descriptor.TypeKey}' returned no rule for '{descriptor.RuleId}'.");
        }

        if (!ReferenceEquals(rule.Descriptor, descriptor))
        {
            rule = new BoundDiscountRule(descriptor, rule);
        }

        return rule;
    }
}

internal sealed class BoundDiscountRule : IDiscountRule
{
    private readonly IDiscountRule _inner;

    public BoundDiscountRule(RuleDescriptor descriptor, IDiscountRule inner)
    {
        Descriptor = descriptor ?? throw new RuleContractException("A bound rule requires a descriptor.");
        _inner = inner ?? throw new RuleContractException("A bound rule requires an inner rule.");
    }

    public RuleDescriptor Descriptor { get; }

    public DiscountProposal Propose(DiscountContext context)
    {
        var proposal = _inner.Propose(context);
        if (proposal is null)
        {
            throw new RuleContractException(
                $"Rule '{Descriptor.RuleId}' returned a null proposal.");
        }

        return new DiscountProposal(Descriptor.RuleId, proposal.Allocations);
    }
}

public interface IRuleCatalog
{
    RuleSnapshot GetSnapshot();
}

public sealed class InMemoryRuleCatalog : IRuleCatalog
{
    private readonly RuleSnapshot _snapshot;

    public InMemoryRuleCatalog(RuleSnapshot snapshot)
    {
        _snapshot = snapshot ?? throw new ValidationException("A catalog requires a rule snapshot.");
    }

    public RuleSnapshot GetSnapshot() => _snapshot;
}
