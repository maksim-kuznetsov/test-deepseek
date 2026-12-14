using DiscountEngine;

namespace DiscountEngine.Tests;

public class ValidationTests
{
    private static readonly Currency Usd = new("USD", 2);
    private static readonly Currency Eur = new("EUR", 2);
    private static readonly DateTime Now = new(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly DefaultDiscountEngine _engine = new();

    [Fact]
    public void Calculate_RejectsDuplicateLineIds()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[]
            {
                TestHelpers.Item("L1", 10m),
                TestHelpers.Item("L1", 20m)
            });

        Assert.Throws<ValidationException>(() =>
            _engine.Calculate(cart, TestHelpers.Snapshot(), Now));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public void Calculate_RejectsNonPositiveQuantity(int quantity)
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("L1", 10m, quantity) });

        Assert.Throws<ValidationException>(() =>
            _engine.Calculate(cart, TestHelpers.Snapshot(), Now));
    }

    [Fact]
    public void Calculate_RejectsNegativeUnitPrice()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("L1", -0.01m) });

        Assert.Throws<ValidationException>(() =>
            _engine.Calculate(cart, TestHelpers.Snapshot(), Now));
    }

    public static IEnumerable<object[]> UnalignedPrices()
    {
        yield return new object[] { new Currency("USD", 2), 10.001m };
        yield return new object[] { new Currency("JPY", 0), 10.5m };
    }

    [Theory]
    [MemberData(nameof(UnalignedPrices))]
    public void Calculate_RejectsUnitPriceNotAlignedToMinorUnit(Currency currency, decimal price)
    {
        var cart = TestHelpers.CartWith(
            currency,
            new[] { TestHelpers.Item("L1", price) });

        Assert.Throws<ValidationException>(() =>
            _engine.Calculate(cart, TestHelpers.Snapshot(), Now));
    }

    [Fact]
    public void Calculate_RejectsNullCartAndSnapshot()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("L1", 10m) });
        var snapshot = TestHelpers.Snapshot();

        Assert.Throws<ValidationException>(() => _engine.Calculate(null!, snapshot, Now));
        Assert.Throws<ValidationException>(() => _engine.Calculate(cart, null!, Now));
    }

    [Fact]
    public void Calculate_AcceptsEmptyCart()
    {
        var cart = TestHelpers.CartWith(Usd, Array.Empty<CartItem>());
        var onlyRule = TestHelpers.Desc("unused", new CategoryPercent("C", 10m));

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(onlyRule), Now);

        Assert.Empty(result.Lines);
        Assert.Empty(result.AppliedRules);
        Assert.Equal(0m, result.GrossTotal);
        Assert.Equal(0m, result.DiscountTotal);
        Assert.Equal(0m, result.PayableTotal);
        Assert.Equal(1L, result.RuleSetVersion);
        Assert.Equal(Now, result.CalculatedAtUtc);
        Assert.Single(result.RejectedRules);
        Assert.Equal(RejectionReasons.NotApplicable, result.RejectedRules[0].ReasonCode);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Calculate_ReportsUnknownPromoCodeWithoutThrowing()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("L1", 100m) },
            " no-such-code ");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(), Now);

        Assert.Empty(result.AppliedRules);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(DiagnosticCodes.UnknownPromoCode, diagnostic.Code);
        Assert.Null(diagnostic.RuleId);
        Assert.Null(diagnostic.LineId);
        Assert.Contains("NO-SUCH-CODE", diagnostic.Message);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Calculate_ReportsDisabledRule()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("L1", 100m) },
            "SAVE");
        var rule = TestHelpers.Desc(
            "disabled",
            new CartPercent(10m),
            promoCode: "SAVE",
            enabled: false);

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Empty(result.AppliedRules);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal("disabled", rejection.RuleId);
        Assert.Equal(RejectionReasons.Disabled, rejection.ReasonCode);
        Assert.Contains(
            result.Diagnostics,
            diagnostic =>
                diagnostic.Code == DiagnosticCodes.Disabled &&
                diagnostic.RuleId == "disabled");
        TestHelpers.AssertCalculationInvariants(result);
    }

    public static IEnumerable<object?[]> InactivePeriodCases()
    {
        yield return new object?[] { Now.AddDays(1), null, RejectionReasons.NotYetValid };
        yield return new object?[] { null, Now, RejectionReasons.Expired };
        yield return new object?[] { null, Now.AddDays(-1), RejectionReasons.Expired };
    }

    [Theory]
    [MemberData(nameof(InactivePeriodCases))]
    public void Calculate_ReportsRuleOutsideItsValidityPeriod(
        DateTime? validFrom,
        DateTime? validTo,
        string expectedReason)
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("L1", 100m) },
            "SAVE");
        var rule = TestHelpers.Desc(
            "timed",
            new CartPercent(10m),
            promoCode: "SAVE",
            validFrom: validFrom,
            validTo: validTo);

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Empty(result.AppliedRules);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal(expectedReason, rejection.ReasonCode);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Calculate_AppliesRuleExactlyAtInclusiveValidFromBoundary()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("L1", 100m) },
            "SAVE");
        var rule = TestHelpers.Desc(
            "timed",
            new CartPercent(10m),
            promoCode: "SAVE",
            validFrom: Now,
            validTo: Now.AddHours(1));

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Single(result.AppliedRules);
        Assert.Equal(10m, result.DiscountTotal);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Calculate_ReportsMissingPromoCode()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("L1", 100m) });
        var rule = TestHelpers.Desc(
            "promo",
            new CartPercent(10m),
            promoCode: "SAVE");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Empty(result.AppliedRules);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal(RejectionReasons.PromoCodeNotApplied, rejection.ReasonCode);
        Assert.Contains(
            result.Diagnostics,
            diagnostic =>
                diagnostic.Code == DiagnosticCodes.PromoCodeNotApplied &&
                diagnostic.RuleId == "promo");
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Calculate_NormalizesDuplicateAndCaseVariantPromoCodes()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("L1", 100m) },
            " save10 ",
            "SAVE10",
            "Save10");
        var rule = TestHelpers.Desc(
            "promo",
            new CartPercent(10m),
            promoCode: "save10");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Single(result.AppliedRules);
        Assert.Equal(10m, result.DiscountTotal);
        Assert.DoesNotContain(
            result.Diagnostics,
            diagnostic => diagnostic.Code == DiagnosticCodes.UnknownPromoCode);
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Calculate_ReportsCurrencyMismatch()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("L1", 100m) },
            "FIXED");
        var rule = TestHelpers.Desc(
            "fixed-eur",
            new FixedCart(10m, Eur),
            promoCode: "FIXED");

        var result = _engine.Calculate(cart, TestHelpers.Snapshot(rule), Now);

        Assert.Empty(result.AppliedRules);
        var rejection = Assert.Single(result.RejectedRules);
        Assert.Equal(RejectionReasons.CurrencyMismatch, rejection.ReasonCode);
        Assert.Contains(
            result.Diagnostics,
            diagnostic =>
                diagnostic.Code == DiagnosticCodes.CurrencyMismatch &&
                diagnostic.RuleId == "fixed-eur");
        TestHelpers.AssertCalculationInvariants(result);
    }

    [Fact]
    public void Calculate_ReportsUnknownDisabledAndExpiredEntriesWithoutBreakingValidRule()
    {
        var cart = TestHelpers.CartWith(
            Usd,
            new[] { TestHelpers.Item("L1", 100m) },
            "UNKNOWN",
            "DISABLED",
            "EXPIRED",
            "VALID");
        var snapshot = TestHelpers.Snapshot(
            TestHelpers.Desc("a-valid", new CartPercent(10m), promoCode: "VALID"),
            TestHelpers.Desc(
                "b-disabled",
                new CartPercent(20m),
                promoCode: "DISABLED",
                enabled: false),
            TestHelpers.Desc(
                "c-expired",
                new CartPercent(30m),
                promoCode: "EXPIRED",
                validTo: Now.AddMinutes(-1)),
            TestHelpers.Desc("d-missing", new CartPercent(40m), promoCode: "NOT-APPLIED"));

        var result = _engine.Calculate(cart, snapshot, Now);

        var applied = Assert.Single(result.AppliedRules);
        Assert.Equal("a-valid", applied.RuleId);
        Assert.Equal(10m, result.DiscountTotal);
        Assert.Equal(90m, result.PayableTotal);
        Assert.Collection(
            result.RejectedRules,
            rejection => Assert.Equal(("b-disabled", RejectionReasons.Disabled),
                (rejection.RuleId, rejection.ReasonCode)),
            rejection => Assert.Equal(("c-expired", RejectionReasons.Expired),
                (rejection.RuleId, rejection.ReasonCode)),
            rejection => Assert.Equal(("d-missing", RejectionReasons.PromoCodeNotApplied),
                (rejection.RuleId, rejection.ReasonCode)));
        Assert.Contains(
            result.Diagnostics,
            diagnostic => diagnostic.Code == DiagnosticCodes.UnknownPromoCode);
        Assert.Contains(
            result.Diagnostics,
            diagnostic => diagnostic.Code == DiagnosticCodes.Disabled);
        Assert.Contains(
            result.Diagnostics,
            diagnostic => diagnostic.Code == DiagnosticCodes.Expired);
        Assert.Contains(
            result.Diagnostics,
            diagnostic => diagnostic.Code == DiagnosticCodes.PromoCodeNotApplied);
        TestHelpers.AssertCalculationInvariants(result);
    }
}
