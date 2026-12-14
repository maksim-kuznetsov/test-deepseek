using DiscountEngine;

namespace DiscountEngine.Tests;

public class CurrencyAndSnapshotTests
{
    private static readonly Currency Usd = new("USD", 2);

    [Fact]
    public void Currency_NormalizesCodeAndExposesDigits()
    {
        var currency = new Currency(" usd ", 2);

        Assert.Equal("USD", currency.Code);
        Assert.Equal(2, currency.DecimalDigits);
        Assert.Equal(2, currency.MinorDigits);
        Assert.Equal(2, currency.MinorUnitDigits);
    }

    [Theory]
    [InlineData("", 2)]
    [InlineData("US", 2)]
    [InlineData("US1", 2)]
    [InlineData("usd", -1)]
    [InlineData("usd", 5)]
    public void Currency_RejectsInvalidDefinition(string code, int digits)
    {
        Assert.Throws<ValidationException>(() => new Currency(code, digits));
    }

    public static IEnumerable<object[]> RoundingCases()
    {
        yield return new object[] { new Currency("USD", 2), 1.005m, 1.01m };
        yield return new object[] { new Currency("USD", 2), 1.015m, 1.02m };
        yield return new object[] { new Currency("USD", 2), 1.004m, 1.00m };
        yield return new object[] { new Currency("USD", 2), -1.005m, -1.01m };
        yield return new object[] { new Currency("JPY", 0), 12.5m, 13m };
    }

    [Theory]
    [MemberData(nameof(RoundingCases))]
    public void Currency_RoundsMidpointsAwayFromZero(
        Currency currency,
        decimal amount,
        decimal expected)
    {
        Assert.Equal(expected, currency.Round(amount));
    }

    [Fact]
    public void Snapshot_ValidatesAndNormalizesDescriptorMetadata()
    {
        var descriptor = TestHelpers.Desc(
            "cart-10",
            new CartPercent(10m),
            promoCode: " save10 ",
            exclusiveGroup: " group ",
            priority: 5);

        var snapshot = new RuleSnapshot(7, new[] { descriptor });

        Assert.Equal(7L, snapshot.Version);
        Assert.Single(snapshot.Rules);
        Assert.Equal("cart-10", snapshot.Rules[0].RuleId);
        Assert.Equal("save10", snapshot.Rules[0].PromoCode);
        Assert.Equal("group", snapshot.Rules[0].ExclusiveGroup);
    }

    [Fact]
    public void Snapshot_AcceptsEmptyRuleSetAndEmptyValidityWindows()
    {
        var snapshot = new RuleSnapshot(1, Array.Empty<RuleDescriptor>());

        Assert.Empty(snapshot.Rules);
    }

    [Fact]
    public void Snapshot_RejectsDuplicateRuleIds()
    {
        var rules = new[]
        {
            TestHelpers.Desc("duplicate", new CartPercent(10m), promoCode: "A"),
            TestHelpers.Desc("duplicate", new CartPercent(20m), promoCode: "B")
        };

        Assert.Throws<ValidationException>(() => new RuleSnapshot(1, rules));
    }

    public static IEnumerable<object[]> PromoRequiredConfigs()
    {
        yield return new object[] { new CartPercent(10m) };
        yield return new object[] { new FixedCart(10m, Usd) };
    }

    [Theory]
    [MemberData(nameof(PromoRequiredConfigs))]
    public void Snapshot_RejectsMissingPromoCodeForRequiredTypes(RuleConfig config)
    {
        var descriptor = TestHelpers.Desc("rule", config);

        Assert.Throws<ValidationException>(() => new RuleSnapshot(1, new[] { descriptor }));
    }

    public static IEnumerable<object[]> InvalidPercentOrIdConfigs()
    {
        yield return new object[] { new CartPercent(-0.01m) };
        yield return new object[] { new CartPercent(100.01m) };
        yield return new object[] { new CategoryPercent("C", -1m) };
        yield return new object[] { new CategoryPercent("C", 101m) };
        yield return new object[] { new CategoryPercent(" ", 10m) };
        yield return new object[] { new Buy3Pay2(" ") };
    }

    [Theory]
    [MemberData(nameof(InvalidPercentOrIdConfigs))]
    public void Snapshot_RejectsInvalidConfigParameters(RuleConfig config)
    {
        var descriptor = TestHelpers.Desc("rule", config, promoCode: "PROMO");

        Assert.Throws<ValidationException>(() => new RuleSnapshot(1, new[] { descriptor }));
    }

    public static IEnumerable<object[]> InvalidFixedCartConfigs()
    {
        yield return new object[] { new FixedCart(0m, Usd) };
        yield return new object[] { new FixedCart(-10m, Usd) };
        yield return new object[] { new FixedCart(10m, Usd, -1m) };
        yield return new object[] { new FixedCart(10.001m, Usd) };
        yield return new object[] { new FixedCart(10m, Usd, 1.001m) };
        yield return new object[] { new FixedCart(10.5m, new Currency("JPY", 0)) };
    }

    [Theory]
    [MemberData(nameof(InvalidFixedCartConfigs))]
    public void Snapshot_RejectsInvalidFixedCartConfig(FixedCart config)
    {
        var descriptor = TestHelpers.Desc("fixed", config, promoCode: "PROMO");

        Assert.Throws<ValidationException>(() => new RuleSnapshot(1, new[] { descriptor }));
    }

    [Fact]
    public void Snapshot_RejectsTypeKeyThatDoesNotMatchConfiguration()
    {
        var descriptor = new RuleDescriptor(
            "rule",
            CartPercent.TypeKeyValue,
            0,
            new Buy3Pay2("P"));

        Assert.Throws<ValidationException>(() => new RuleSnapshot(1, new[] { descriptor }));
    }

    [Fact]
    public void Snapshot_RejectsUnresolvedConflictReference()
    {
        var descriptor = TestHelpers.Desc(
            "rule",
            new CategoryPercent("C", 10m),
            conflictsWith: new[] { "missing" });

        Assert.Throws<ValidationException>(() => new RuleSnapshot(1, new[] { descriptor }));
    }

    [Fact]
    public void Snapshot_RejectsBlankConflictReference()
    {
        var descriptor = TestHelpers.Desc(
            "rule",
            new CategoryPercent("C", 10m),
            conflictsWith: new[] { " " });

        Assert.Throws<ValidationException>(() => new RuleSnapshot(1, new[] { descriptor }));
    }

    [Fact]
    public void Snapshot_RejectsSelfConflict()
    {
        var descriptor = TestHelpers.Desc(
            "rule",
            new CategoryPercent("C", 10m),
            conflictsWith: new[] { "rule" });

        Assert.Throws<ValidationException>(() => new RuleSnapshot(1, new[] { descriptor }));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Snapshot_RejectsNonIncreasingValidityRange(int mode)
    {
        var start = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var validTo = mode == 0 ? start : start.AddHours(-1);
        var descriptor = TestHelpers.Desc(
            "rule",
            new CategoryPercent("C", 10m),
            validFrom: start,
            validTo: validTo);

        Assert.Throws<ValidationException>(() => new RuleSnapshot(1, new[] { descriptor }));
    }

    [Fact]
    public void Snapshot_RejectsNullRuleList()
    {
        Assert.Throws<ValidationException>(() => new RuleSnapshot(1, null!));
    }
}
