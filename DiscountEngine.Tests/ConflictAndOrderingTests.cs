using DiscountEngine;

namespace DiscountEngine.Tests;

public class ConflictAndOrderingTests
{
    private static readonly Currency Usd = new("USD", 2);
    private static readonly DateTime Now = new(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly DefaultDiscountEngine _engine = new();

    [Fact]
    public void DefaultResolver_HigherPriorityWinsExclusiveGroupEvenWithSmallerDiscount()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "SALE");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc(
                "low-priority-big",
                new CartPercent(50m),
                promoCode: "SALE",
                priority: 10,
                exclusiveGroup: "G"),
            TestHelpers.Desc(
                "high-priority-small",
                new CartPercent(10m),
                promoCode: "SALE",
                priority: 20,
                exclusiveGroup: "G"));

        var result = _engine.Calculate(cart, snapshot, Now);

        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal("high-priority-small", applied.RuleId);
        Assert.Equal(10m, result.DiscountTotal);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal("low-priority-big", rejection.RuleId);
        Assert.Equal(RejectionReasons.ExclusiveGroupOccupied, rejection.ReasonCode);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void DefaultResolver_EqualPriorityTieIsResolvedByRuleIdOrdinal()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "SALE");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc(
                "B-rule",
                new CartPercent(20m),
                promoCode: "SALE",
                priority: 5,
                exclusiveGroup: "G"),
            TestHelpers.Desc(
                "A-rule",
                new CartPercent(10m),
                promoCode: "SALE",
                priority: 5,
                exclusiveGroup: "G"));

        var result = _engine.Calculate(cart, snapshot, Now);

        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal("A-rule", applied.RuleId);
        Assert.Equal(10m, result.DiscountTotal);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal("B-rule", rejection.RuleId);
        Assert.Equal(RejectionReasons.ExclusiveGroupOccupied, rejection.ReasonCode);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void DefaultResolver_TreatsConflictsAsSymmetric()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "SALE");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc(
                "a-challenger",
                new CartPercent(50m),
                promoCode: "SALE",
                priority: 10,
                conflictsWith: new[] { "b-accepted" }),
            TestHelpers.Desc(
                "b-accepted",
                new CartPercent(20m),
                promoCode: "SALE",
                priority: 20));

        var result = _engine.Calculate(cart, snapshot, Now);

        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal("b-accepted", applied.RuleId);
        Assert.Equal(20m, result.DiscountTotal);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal("a-challenger", rejection.RuleId);
        Assert.Equal(RejectionReasons.ConflictsWith("b-accepted"), rejection.ReasonCode);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void OnePromoCodeCanSelectSeveralCompatibleRules()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "COMBO");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc(
                "percent",
                new CartPercent(10m),
                promoCode: "COMBO",
                priority: 20),
            TestHelpers.Desc(
                "fixed",
                new FixedCart(5m, Usd),
                promoCode: "COMBO",
                priority: 10));

        var result = _engine.Calculate(cart, snapshot, Now);

        Assert.Equal(2, result.AppliedRules.Count);
        Assert.Equal(15m, result.DiscountTotal);
        Assert.Equal(85m, result.PayableTotal);
        Assert.Collection(
            result.AppliedRules,
            first => Assert.Equal("percent", first.RuleId),
            second => Assert.Equal("fixed", second.RuleId));
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void EqualPriorityRulesApplyInRuleIdOrdinalOrder()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "SALE");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc(
                "b-fixed",
                new FixedCart(10m, Usd),
                promoCode: "SALE",
                priority: 5),
            TestHelpers.Desc(
                "a-percent",
                new CartPercent(50m),
                promoCode: "SALE",
                priority: 5));

        var result = _engine.Calculate(cart, snapshot, Now);

        Assert.Equal(60m, result.DiscountTotal);
        Assert.Equal(40m, result.PayableTotal);
        Assert.Collection(
            result.AppliedRules,
            first =>
            {
                Assert.Equal("a-percent", first.RuleId);
                Assert.Equal(1, first.Order);
                Assert.Equal(50m, first.Applied);
            },
            second =>
            {
                Assert.Equal("b-fixed", second.RuleId);
                Assert.Equal(2, second.Order);
                Assert.Equal(10m, second.Applied);
            });
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void ResolverDecision_IsNotReconsideredWhenAcceptedRuleLaterProducesZero()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "FULL",
            "SALE");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("full", new CartPercent(100m), promoCode: "FULL", priority: 30),
            TestHelpers.Desc(
                "group-a",
                new CartPercent(10m),
                promoCode: "SALE",
                priority: 20,
                exclusiveGroup: "G"),
            TestHelpers.Desc(
                "group-b",
                new CartPercent(20m),
                promoCode: "SALE",
                priority: 10,
                exclusiveGroup: "G"));

        var result = _engine.Calculate(cart, snapshot, Now);

        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal("full", applied.RuleId);
        Assert.Equal(100m, result.DiscountTotal);
        Assert.Equal(0m, result.PayableTotal);
        Assert.Collection(
            result.RejectedRules,
            first =>
            {
                Assert.Equal("group-a", first.RuleId);
                Assert.Equal(RejectionReasons.ZeroAppliedDiscount, first.ReasonCode);
            },
            second =>
            {
                Assert.Equal("group-b", second.RuleId);
                Assert.Equal(RejectionReasons.ExclusiveGroupOccupied, second.ReasonCode);
            });
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void CustomConflictResolver_CanReplacePriorityPolicyWithLargestProposal()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "SALE");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc(
                "high-priority-small",
                new CartPercent(10m),
                promoCode: "SALE",
                priority: 20,
                exclusiveGroup: "G"),
            TestHelpers.Desc(
                "low-priority-big",
                new CartPercent(50m),
                promoCode: "SALE",
                priority: 10,
                exclusiveGroup: "G"));
        var engine = new DefaultDiscountEngine(new GainFirstConflictResolver());

        var result = engine.Calculate(cart, snapshot, Now);

        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal("low-priority-big", applied.RuleId);
        Assert.Equal(50m, result.DiscountTotal);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal("high-priority-small", rejection.RuleId);
        Assert.Equal(RejectionReasons.ExclusiveGroupOccupied, rejection.ReasonCode);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Result_DoesNotDependOnLineCodeOrRuleOrder()
    {
        var itemsInFirstOrder = new[]
        {
            TestHelpers.Item("B", 50m, categoryId: "C"),
            TestHelpers.Item("A", 100m, categoryId: "C"),
            TestHelpers.Item("C", 25m, categoryId: "Other")
        };
        var itemsInSecondOrder = new[]
        {
            TestHelpers.Item("C", 25m, categoryId: "Other"),
            TestHelpers.Item("B", 50m, categoryId: "C"),
            TestHelpers.Item("A", 100m, categoryId: "C")
        };
        var firstCart = TestHelpers.CartWith(
            Usd,
            itemsInFirstOrder,
            " save ",
            "FIX",
            "SAVE");
        var secondCart = TestHelpers.CartWith(
            Usd,
            itemsInSecondOrder,
            "FIX",
            "SAVE",
            "save");

        var rulesInFirstOrder = new[]
        {
            TestHelpers.Desc(
                "z-percent",
                new CartPercent(10m),
                promoCode: "SAVE",
                priority: 30),
            TestHelpers.Desc(
                "a-fixed",
                new FixedCart(5m, Usd),
                promoCode: "FIX",
                priority: 20),
            TestHelpers.Desc(
                "n-category",
                new CategoryPercent("C", 20m),
                promoCode: "SAVE",
                priority: 15),
            TestHelpers.Desc(
                "m-conflict",
                new CartPercent(40m),
                promoCode: "SAVE",
                priority: 5,
                conflictsWith: new[] { "z-percent" }),
            TestHelpers.Desc(
                "d-disabled",
                new CartPercent(30m),
                promoCode: "SAVE",
                priority: 40,
                enabled: false)
        };
        var rulesInSecondOrder = rulesInFirstOrder.Reverse().ToArray();
        var firstSnapshot = TestHelpers.Snapshot(rulesInFirstOrder);
        var secondSnapshot = TestHelpers.Snapshot(rulesInSecondOrder);

        var firstResult = _engine.Calculate(firstCart, firstSnapshot, Now);
        var secondResult = _engine.Calculate(secondCart, secondSnapshot, Now);
        var repeatedResult = _engine.Calculate(firstCart, firstSnapshot, Now);

        Assert.Equal(
            TestHelpers.Fingerprint(firstResult),
            TestHelpers.Fingerprint(secondResult));
        Assert.Equal(
            TestHelpers.Fingerprint(firstResult),
            TestHelpers.Fingerprint(repeatedResult));
        Assert.Equal(3, firstResult.AppliedRules.Count);
        Assert.True(firstResult.PayableTotal > 0m);
        TestHelpers.AssertCalculationInvariants(firstResult);
    }

    [Fact]
    public void Engine_ConcurrentCalculationsAreDeterministic()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("A", 100m),
                TestHelpers.Item("B", 50m)
            },
            "SALE",
            "FIXED");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("percent", new CartPercent(10m), promoCode: "SALE", priority: 20),
            TestHelpers.Desc("fixed", new FixedCart(5m, Usd), promoCode: "FIXED", priority: 10));
        var engine = new DefaultDiscountEngine();
        var expected = TestHelpers.Fingerprint(engine.Calculate(cart, snapshot, Now));
        var actual = new string[16];

        Parallel.For(
            0,
            actual.Length,
            index => actual[index] = TestHelpers.Fingerprint(engine.Calculate(cart, snapshot, Now)));

        Assert.All(actual, value => Assert.Equal(expected, value));
    }

    private sealed class GainFirstConflictResolver : IConflictResolver
    {
        public Resolution Resolve(IReadOnlyList<RuleCandidate> candidates, RuleSnapshot snapshot)
        {
            var descriptorById = snapshot.Rules.ToDictionary(
                descriptor => descriptor.RuleId,
                StringComparer.Ordinal);
            var ordered = candidates
                .OrderByDescending(
                    candidate => candidate.Proposal.Allocations.Sum(allocation => allocation.Amount))
                .ThenBy(candidate => candidate.RuleId, StringComparer.Ordinal)
                .ToList();
            var accepted = new List<RuleCandidate>();
            var rejected = new List<RejectedRule>();

            foreach (var candidate in ordered)
            {
                var descriptor = descriptorById[candidate.RuleId];
                string? reason = null;

                foreach (var acceptedCandidate in accepted)
                {
                    var acceptedDescriptor = descriptorById[acceptedCandidate.RuleId];
                    if (descriptor.ExclusiveGroup is not null &&
                        string.Equals(
                            descriptor.ExclusiveGroup,
                            acceptedDescriptor.ExclusiveGroup,
                            StringComparison.Ordinal))
                    {
                        reason = RejectionReasons.ExclusiveGroupOccupied;
                        break;
                    }

                    var conflicts = acceptedDescriptor.ConflictsWith.Contains(
                                        descriptor.RuleId,
                                        StringComparer.Ordinal) ||
                                    descriptor.ConflictsWith.Contains(
                                        acceptedDescriptor.RuleId,
                                        StringComparer.Ordinal);

                    if (conflicts)
                    {
                        reason = RejectionReasons.ConflictsWith(acceptedDescriptor.RuleId);
                        break;
                    }
                }

                if (reason is null)
                {
                    accepted.Add(candidate);
                }
                else
                {
                    rejected.Add(new RejectedRule(candidate.RuleId, reason));
                }
            }

            return new Resolution(accepted, rejected);
        }
    }
}
