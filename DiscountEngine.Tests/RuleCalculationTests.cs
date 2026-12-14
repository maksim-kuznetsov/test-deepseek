using DiscountEngine;

namespace DiscountEngine.Tests;

public class RuleCalculationTests
{
    private static readonly Currency Usd = new("USD", 2);
    private static readonly DateTime Now = new(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly DefaultDiscountEngine _engine = new();

    [Fact]
    public void CartPercent_DiscountsEveryLineProportionally()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("A", 100m),
                TestHelpers.Item("B", 50m)
            },
            "PCT");
        var rule = TestHelpers.Desc("cart-10", new CartPercent(10m), promoCode: "PCT");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Equal(150m, result.GrossTotal);
        Assert.Equal(15m, result.DiscountTotal);
        Assert.Equal(135m, result.PayableTotal);
        Assert.Collection(
            result.Lines,
            line =>
            {
                Assert.Equal("A", line.LineId);
                Assert.Equal(10m, line.Discount);
                Assert.Equal(90m, line.Net);
            },
            line =>
            {
                Assert.Equal("B", line.LineId);
                Assert.Equal(5m, line.Discount);
                Assert.Equal(45m, line.Net);
            });
        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal("cart-10", applied.RuleId);
        Assert.Equal(1, applied.Order);
        Assert.Equal(15m, applied.Requested);
        Assert.Equal(15m, applied.Applied);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void SequentialPercentRules_UseTheAlreadyReducedBalance()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "SALE");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("first", new CartPercent(50m), promoCode: "SALE", priority: 20),
            TestHelpers.Desc("second", new CartPercent(50m), promoCode: "SALE", priority: 10));

        var result = _engine.Calculate(cart, snapshot, Now);

        Assert.Equal(75m, result.DiscountTotal);
        Assert.Equal(25m, result.PayableTotal);
        Assert.Collection(
            result.AppliedRules,
            first =>
            {
                Assert.Equal("first", first.RuleId);
                Assert.Equal(1, first.Order);
                Assert.Equal(50m, first.Requested);
                Assert.Equal(50m, first.Applied);
            },
            second =>
            {
                Assert.Equal("second", second.RuleId);
                Assert.Equal(2, second.Order);
                Assert.Equal(25m, second.Requested);
                Assert.Equal(25m, second.Applied);
            });
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void PercentRule_RoundsAwayFromZeroAtTheMidpoint()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 0.01m) },
            "HALF");
        var rule = TestHelpers.Desc("half-cent", new CartPercent(50m), promoCode: "HALF");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Equal(0.01m, result.DiscountTotal);
        Assert.Equal(0m, result.PayableTotal);
        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal(0.01m, applied.Requested);
        Assert.Equal(0.01m, applied.Applied);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void PercentRule_DistributesRoundedTotalUsingLargestRemaindersAndLineIdTieBreak()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("C", 0.01m),
                TestHelpers.Item("B", 0.01m),
                TestHelpers.Item("A", 0.01m)
            },
            "SPLIT");
        var rule = TestHelpers.Desc("split", new CartPercent(50m), promoCode: "SPLIT");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Equal(0.03m, result.GrossTotal);
        Assert.Equal(0.02m, result.DiscountTotal);
        Assert.Equal(0.01m, result.PayableTotal);
        Assert.Collection(
            result.Lines,
            line =>
            {
                Assert.Equal("A", line.LineId);
                Assert.Equal(0.01m, line.Discount);
                Assert.Equal(0m, line.Net);
            },
            line =>
            {
                Assert.Equal("B", line.LineId);
                Assert.Equal(0.01m, line.Discount);
                Assert.Equal(0m, line.Net);
            },
            line =>
            {
                Assert.Equal("C", line.LineId);
                Assert.Equal(0m, line.Discount);
                Assert.Equal(0.01m, line.Net);
            });
        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal(0.02m, applied.Requested);
        Assert.Equal(0.02m, applied.Applied);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void PercentRule_TinyRoundedToZeroIsNotApplied()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 0.01m) },
            "TINY");
        var rule = TestHelpers.Desc("tiny", new CartPercent(4.9m), promoCode: "TINY");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Empty(result.AppliedRules);
        Assert.Equal(0m, result.DiscountTotal);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal(RejectionReasons.NotApplicable, rejection.ReasonCode);
        Assert.Contains(
            result.Diagnostics,
            diagnostic =>
                diagnostic.Code == DiagnosticCodes.NotApplicable &&
                diagnostic.RuleId == "tiny");
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void CategoryPercent_TouchesOnlyLinesInTargetCategory()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("A", 100m, categoryId: "Books"),
                TestHelpers.Item("B", 100m, categoryId: "Toys")
            },
            "BOOKS");
        var rule = TestHelpers.Desc(
            "books-25",
            new CategoryPercent("Books", 25m),
            promoCode: "BOOKS");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Equal(25m, result.DiscountTotal);
        Assert.Equal(175m, result.PayableTotal);
        Assert.Collection(
            result.Lines,
            line =>
            {
                Assert.Equal("A", line.LineId);
                Assert.Equal(25m, line.Discount);
                Assert.Equal(75m, line.Net);
            },
            line =>
            {
                Assert.Equal("B", line.LineId);
                Assert.Equal(0m, line.Discount);
                Assert.Equal(100m, line.Net);
            });
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void CategoryPercent_WithNullPromoCodeIsAnAutomaticRule()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("A", 100m, categoryId: "Books"),
                TestHelpers.Item("B", 100m, categoryId: "Toys")
            });
        var rule = TestHelpers.Desc("books-auto", new CategoryPercent("Books", 10m));

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Single(result.AppliedRules);
        Assert.Equal(10m, result.DiscountTotal);
        Assert.Equal(190m, result.PayableTotal);
        TestHelpers.AssertCalculationInvariants(result);
    }

    public static IEnumerable<object[]> MinSubtotalCases()
    {
        yield return new object[] { 100m, 100m, 10m, true };
        yield return new object[] { 100m, 99.99m, 10m, true };
        yield return new object[] { 100m, 100.01m, 0m, false };
        yield return new object[] { 100m, 0m, 10m, true };
    }

    [Theory]
    [MemberData(nameof(MinSubtotalCases))]
    public void FixedCart_MinSubtotalIsInclusiveAndBasedOnOriginalSubtotal(
        decimal subtotal,
        decimal minSubtotal,
        decimal expectedDiscount,
        bool expectApplied)
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", subtotal) },
            "FIXED");
        var rule = TestHelpers.Desc(
            "fixed",
            new FixedCart(10m, Usd, minSubtotal),
            promoCode: "FIXED");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Equal(expectedDiscount, result.DiscountTotal);
        if (expectApplied)
        {
            Assert.Single(result.AppliedRules);
        }
        else
        {
            Assert.Empty(result.AppliedRules);
            var rejection = Assert.Single(result.RejectedRules);
            Assert.Equal(RejectionReasons.NotApplicable, rejection.ReasonCode);
        }

        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void FixedCart_AllocatesProportionallyToCurrentLineBalances()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("A", 75m),
                TestHelpers.Item("B", 25m)
            },
            "FIXED");
        var rule = TestHelpers.Desc(
            "fixed",
            new FixedCart(20m, Usd),
            promoCode: "FIXED");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Equal(20m, result.DiscountTotal);
        Assert.Collection(
            result.Lines,
            line =>
            {
                Assert.Equal("A", line.LineId);
                Assert.Equal(15m, line.Discount);
                Assert.Equal(60m, line.Net);
            },
            line =>
            {
                Assert.Equal("B", line.LineId);
                Assert.Equal(5m, line.Discount);
                Assert.Equal(20m, line.Net);
            });
        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal(20m, applied.Requested);
        Assert.Equal(20m, applied.Applied);
        Assert.Collection(
            applied.Allocations,
            allocation =>
            {
                Assert.Equal("A", allocation.LineId);
                Assert.Equal(15m, allocation.Amount);
            },
            allocation =>
            {
                Assert.Equal("B", allocation.LineId);
                Assert.Equal(5m, allocation.Amount);
            });
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void FixedCart_AmountLargerThanRemainderIsCappedToZeroPayable()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("A", 100m),
                TestHelpers.Item("B", 10m)
            },
            "FIXED");
        var rule = TestHelpers.Desc(
            "fixed",
            new FixedCart(1000m, Usd),
            promoCode: "FIXED");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Equal(110m, result.GrossTotal);
        Assert.Equal(110m, result.DiscountTotal);
        Assert.Equal(0m, result.PayableTotal);
        Assert.All(result.Lines, line => Assert.Equal(0m, line.Net));
        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal(1000m, applied.Requested);
        Assert.Equal(110m, applied.Applied);
        Assert.Contains(
            result.Diagnostics,
            diagnostic =>
                diagnostic.Code == DiagnosticCodes.Capped &&
                diagnostic.RuleId == "fixed");
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void FixedCart_MinSubtotalUsesOriginalSubtotalEvenAfterEarlierDiscount()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "PERCENT",
            "FIXED");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("percent", new CartPercent(50m), promoCode: "PERCENT", priority: 20),
            TestHelpers.Desc(
                "fixed",
                new FixedCart(10m, Usd, 100m),
                promoCode: "FIXED",
                priority: 10));

        var result = _engine.Calculate(cart, snapshot, Now);

        Assert.Equal(60m, result.DiscountTotal);
        Assert.Equal(40m, result.PayableTotal);
        Assert.Collection(
            result.AppliedRules,
            first => Assert.Equal("percent", first.RuleId),
            second =>
            {
                Assert.Equal("fixed", second.RuleId);
                Assert.Equal(10m, second.Requested);
                Assert.Equal(10m, second.Applied);
            });
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(3, 1)]
    [InlineData(4, 1)]
    [InlineData(5, 1)]
    [InlineData(6, 2)]
    [InlineData(7, 2)]
    [InlineData(8, 2)]
    [InlineData(9, 3)]
    public void Buy3Pay2_FreeUnitCountFollowsFullTriples(int quantity, int freeUnits)
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 10m, quantity, productId: "P") },
            "B3P2");
        var rule = TestHelpers.Desc(
            "buy3pay2",
            new Buy3Pay2("P"),
            promoCode: "B3P2");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Equal(10m * freeUnits, result.DiscountTotal);

        if (freeUnits == 0)
        {
            Assert.Empty(result.AppliedRules);
            var rejection = Assert.Single(result.RejectedRules);
            Assert.Equal(RejectionReasons.NotApplicable, rejection.ReasonCode);
        }
        else
        {
            var applied = Assert.Single(result.AppliedRules);
            Assert.Equal(10m * freeUnits, applied.Applied);
        }

        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Buy3Pay2_SortsDifferentLinePricesDescendingAndFreesTheCheapestUnit()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("A", 100m, quantity: 2, productId: "P"),
                TestHelpers.Item("B", 50m, quantity: 1, productId: "P")
            },
            "B3P2");
        var rule = TestHelpers.Desc(
            "buy3pay2",
            new Buy3Pay2("P"),
            promoCode: "B3P2");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Equal(50m, result.DiscountTotal);
        Assert.Equal(200m, result.PayableTotal);
        var line = result.Lines.Single(candidate => candidate.LineId == "B");
        Assert.Equal(50m, line.Discount);
        Assert.Equal(0m, line.Net);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Buy3Pay2_BreaksEqualPriceTiesByLineIdOrdinal()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("Z", 100m, quantity: 2, productId: "P"),
                TestHelpers.Item("A", 100m, quantity: 1, productId: "P")
            },
            "B3P2");
        var rule = TestHelpers.Desc(
            "buy3pay2",
            new Buy3Pay2("P"),
            promoCode: "B3P2");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Equal(100m, result.DiscountTotal);
        var discountedLine = result.Lines.Single(candidate => candidate.LineId == "Z");
        Assert.Equal(100m, discountedLine.Discount);
        Assert.Equal(100m, discountedLine.Net);
        var untouchedLine = result.Lines.Single(candidate => candidate.LineId == "A");
        Assert.Equal(0m, untouchedLine.Discount);
        Assert.Equal(100m, untouchedLine.Net);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Buy3Pay2_OnlyAggregatesTheConfiguredProduct()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("A", 10m, quantity: 2, productId: "P"),
                TestHelpers.Item("B", 100m, quantity: 2, productId: "Q"),
                TestHelpers.Item("C", 10m, quantity: 1, productId: "P")
            },
            "B3P2");
        var rule = TestHelpers.Desc(
            "buy3pay2",
            new Buy3Pay2("P"),
            promoCode: "B3P2");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Equal(10m, result.DiscountTotal);
        var other = result.Lines.Single(candidate => candidate.LineId == "B");
        Assert.Equal(0m, other.Discount);
        Assert.Equal(200m, other.Net);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Buy3Pay2_ZeroPricedUnitsProduceNoDiscount()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 0m, quantity: 3, productId: "P") },
            "B3P2");
        var rule = TestHelpers.Desc(
            "buy3pay2",
            new Buy3Pay2("P"),
            promoCode: "B3P2");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Empty(result.AppliedRules);
        Assert.Equal(0m, result.DiscountTotal);
        Assert.Equal(RejectionReasons.NotApplicable, Assert.Single(result.RejectedRules).ReasonCode);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Buy3Pay2_UsesCurrentUnitPriceAfterAnEarlierDiscount()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m, quantity: 3, productId: "P") },
            "PERCENT",
            "B3P2");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("percent", new CartPercent(50m), promoCode: "PERCENT", priority: 20),
            TestHelpers.Desc("buy3pay2", new Buy3Pay2("P"), promoCode: "B3P2", priority: 10));

        var result = _engine.Calculate(cart, snapshot, Now);

        Assert.Equal(200m, result.DiscountTotal);
        Assert.Equal(100m, result.PayableTotal);
        Assert.Collection(
            result.AppliedRules,
            first => Assert.Equal(150m, first.Applied),
            second =>
            {
                Assert.Equal("buy3pay2", second.RuleId);
                Assert.Equal(50m, second.Requested);
                Assert.Equal(50m, second.Applied);
            });
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void OverlappingQuantityPromotions_ApplySequentiallyWhenNotConflicting()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m, quantity: 3, productId: "P") },
            "B3P2");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc(
                "buy3pay2-first",
                new Buy3Pay2("P"),
                promoCode: "B3P2",
                priority: 20),
            TestHelpers.Desc(
                "buy3pay2-second",
                new Buy3Pay2("P"),
                promoCode: "B3P2",
                priority: 10));

        var result = _engine.Calculate(cart, snapshot, Now);

        Assert.Equal(2, result.AppliedRules.Count);
        Assert.Equal(166.67m, result.DiscountTotal);
        Assert.Equal(133.33m, result.PayableTotal);
        Assert.Collection(
            result.AppliedRules,
            first =>
            {
                Assert.Equal("buy3pay2-first", first.RuleId);
                Assert.Equal(100m, first.Applied);
            },
            second =>
            {
                Assert.Equal("buy3pay2-second", second.RuleId);
                Assert.Equal(66.67m, second.Requested);
                Assert.Equal(66.67m, second.Applied);
            });
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void FullyConsumingRule_MakesFollowingFixedRuleProduceZeroAppliedDiscount()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 100m) },
            "FULL",
            "FIXED");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("full", new CartPercent(100m), promoCode: "FULL", priority: 20),
            TestHelpers.Desc("fixed", new FixedCart(10m, Usd), promoCode: "FIXED", priority: 10));

        var result = _engine.Calculate(cart, snapshot, Now);

        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal("full", applied.RuleId);
        Assert.Equal(100m, applied.Applied);
        Assert.Equal(0m, result.PayableTotal);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal("fixed", rejection.RuleId);
        Assert.Equal(RejectionReasons.ZeroAppliedDiscount, rejection.ReasonCode);
        Assert.Contains(
            result.Diagnostics,
            diagnostic =>
                diagnostic.Code == DiagnosticCodes.ZeroAppliedDiscount &&
                diagnostic.RuleId == "fixed");
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void AcceptedRule_ThatRoundsToZeroAfterEarlierDiscount_IsReportedAsZeroApplied()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("A", 0.10m) },
            "FIRST",
            "SECOND");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("first", new CartPercent(90m), promoCode: "FIRST", priority: 20),
            TestHelpers.Desc("second", new CartPercent(10m), promoCode: "SECOND", priority: 10));

        var result = _engine.Calculate(cart, snapshot, Now);

        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal("first", applied.RuleId);
        Assert.Equal(0.09m, applied.Applied);
        Assert.Equal(0.01m, result.PayableTotal);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal("second", rejection.RuleId);
        Assert.Equal(RejectionReasons.ZeroAppliedDiscount, rejection.ReasonCode);
        Assert.Contains(
            result.Diagnostics,
            diagnostic =>
                diagnostic.Code == DiagnosticCodes.ZeroAppliedDiscount &&
                diagnostic.RuleId == "second");
        TestHelpers.AssertCalculationInvariants(result);
    }
}
