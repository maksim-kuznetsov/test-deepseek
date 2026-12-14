using DiscountEngine;

namespace DiscountEngine.Tests;

public class ExtensibilityTests
{
    private static readonly Currency Usd = new("USD", 2);
    private static readonly DateTime Now = new(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void CustomRuleRegisteredByTypeKey_IsUsedWithoutChangingTheEngine()
    {
        var registry = RuleRegistry.CreateEmpty();
        registry.Register(new LineAmountRuleFactory());
        var engine = new DefaultDiscountEngine(registry);
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("A", 100m),
                TestHelpers.Item("B", 50m)
            });
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("custom", new LineAmountConfig("B", 20m)));

        var result = engine.Calculate(cart, snapshot, Now);

        Assert.Equal(20m, result.DiscountTotal);
        Assert.Equal(130m, result.PayableTotal);
        Assert.Collection(
            result.Lines,
            line =>
            {
                Assert.Equal("A", line.LineId);
                Assert.Equal(0m, line.Discount);
            },
            line =>
            {
                Assert.Equal("B", line.LineId);
                Assert.Equal(20m, line.Discount);
                Assert.Equal(30m, line.Net);
            });
        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal("custom", applied.RuleId);
        Assert.Equal(20m, applied.Applied);
        Assert.Empty(result.RejectedRules);
        TestHelpers.AssertCalculationInvariants(result);
    }

    public static IEnumerable<object[]> InvalidCustomProposals()
    {
        yield return new object[] { "missing", 10m };
        yield return new object[] { "A", -1m };
    }

    [Theory]
    [MemberData(nameof(InvalidCustomProposals))]
    public void RuleWithUnknownLineOrNegativeAmount_ViolatesRuleContract(
        string lineId,
        decimal amount)
    {
        var registry = RuleRegistry.CreateEmpty();
        registry.Register(new LineAmountRuleFactory());
        var engine = new DefaultDiscountEngine(registry);
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) });
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("bad", new LineAmountConfig(lineId, amount)));

        Assert.Throws<RuleContractException>(() => engine.Calculate(cart, snapshot, Now));
    }

    [Fact]
    public void RuleViolatingContractOnlyAfterAnEarlierDiscount_FailsAtApplicationTime()
    {
        var registry = new RuleRegistry();
        registry.Register(new LineAmountRuleFactory());
        var engine = new DefaultDiscountEngine(registry);
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "FIRST");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc(
                "first",
                new CartPercent(50m),
                promoCode: "FIRST",
                priority: 20),
            TestHelpers.Desc(
                "broken-later",
                new LineAmountConfig("A", 10m, violateAfterDiscount: true),
                priority: 10));

        Assert.Throws<RuleContractException>(() => engine.Calculate(cart, snapshot, Now));
    }

    [Fact]
    public void Calculate_ReportsUnregisteredRuleTypeWithoutBreakingOtherRules()
    {
        var engine = new DefaultDiscountEngine();
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "SAVE");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("unknown", new LineAmountConfig("A", 10m)),
            TestHelpers.Desc("known", new CartPercent(10m), promoCode: "SAVE"));

        var result = engine.Calculate(cart, snapshot, Now);

        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal("known", applied.RuleId);
        Assert.Equal(10m, result.DiscountTotal);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal("unknown", rejection.RuleId);
        Assert.Equal(RejectionReasons.UnknownRuleType, rejection.ReasonCode);
        Assert.Contains(
            result.Diagnostics,
            diagnostic =>
                diagnostic.Code == DiagnosticCodes.UnknownRuleType &&
                diagnostic.RuleId == "unknown");
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void RuleRegistry_ContainsBuiltInFactoriesByDefault()
    {
        var registry = new RuleRegistry();

        Assert.Contains(CartPercent.TypeKeyValue, registry.RegisteredTypeKeys);
        Assert.Contains(FixedCart.TypeKeyValue, registry.RegisteredTypeKeys);
        Assert.Contains(CategoryPercent.TypeKeyValue, registry.RegisteredTypeKeys);
        Assert.Contains(Buy3Pay2.TypeKeyValue, registry.RegisteredTypeKeys);
    }

    [Fact]
    public void InMemoryRuleCatalog_ReturnsTheSameValidatedSnapshot()
    {
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("rule", new CategoryPercent("C", 10m)));
        var catalog = new InMemoryRuleCatalog(snapshot);

        Assert.Same(snapshot, catalog.GetSnapshot());
    }

    private sealed record LineAmountConfig : RuleConfig
    {
        public const string Key = "TestLineAmount";

        public string LineId { get; }

        public decimal Amount { get; }

        public bool ViolateAfterDiscount { get; }

        public LineAmountConfig(string lineId, decimal amount, bool violateAfterDiscount = false)
        {
            LineId = lineId;
            Amount = amount;
            ViolateAfterDiscount = violateAfterDiscount;
        }

        public override string TypeKey => Key;
    }

    private sealed class LineAmountRule : IDiscountRule
    {
        private readonly LineAmountConfig _config;

        public LineAmountRule(LineAmountConfig config)
        {
            _config = config;
            Descriptor = new RuleDescriptor("prototype", LineAmountConfig.Key, 0, config);
        }

        public RuleDescriptor Descriptor { get; }

        public DiscountProposal Propose(DiscountContext context)
        {
            var lineId = _config.ViolateAfterDiscount &&
                         context.PricingState.TotalRemaining < context.PricingState.TotalGross
                ? "missing-after-discount"
                : _config.LineId;

            return new DiscountProposal(
                Descriptor.RuleId,
                new[] { new LineDiscount(lineId, _config.Amount) });
        }
    }

    private sealed class LineAmountRuleFactory : IDiscountRuleFactory
    {
        public string TypeKey => LineAmountConfig.Key;

        public IDiscountRule Create(RuleConfig config)
        {
            if (config is not LineAmountConfig typedConfig)
            {
                throw new ValidationException("Unsupported custom configuration.");
            }

            return new LineAmountRule(typedConfig);
        }
    }
}
