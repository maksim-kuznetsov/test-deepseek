using System.Text;
using DiscountEngine;

namespace DiscountEngine.Tests;

internal static class TestHelpers
{
    public static CartItem Item(
        string lineId,
        decimal unitPrice,
        int quantity = 1,
        string productId = "P",
        string categoryId = "C")
    {
        return new CartItem(lineId, productId, categoryId, unitPrice, quantity);
    }

    public static Cart CartWith(
        Currency currency,
        IReadOnlyList<CartItem> items,
        params string[] promoCodes)
    {
        return new Cart("cart", currency, items, promoCodes);
    }

    public static RuleDescriptor Desc(
        string ruleId,
        RuleConfig config,
        string? promoCode = null,
        int priority = 0,
        string? exclusiveGroup = null,
        IEnumerable<string>? conflictsWith = null,
        bool enabled = true,
        DateTime? validFrom = null,
        DateTime? validTo = null)
    {
        return new RuleDescriptor(
            ruleId,
            config.TypeKey,
            priority,
            config,
            promoCode,
            exclusiveGroup,
            conflictsWith,
            enabled,
            validFrom,
            validTo);
    }

    public static RuleSnapshot Snapshot(params RuleDescriptor[] rules)
    {
        return new RuleSnapshot(1, rules);
    }

    public static string Fingerprint(CalculationResult result)
    {
        var builder = new StringBuilder();
        builder.AppendLine(
            $"result|{result.Currency.Code}|{result.Currency.DecimalDigits}|{result.GrossTotal}|" +
            $"{result.DiscountTotal}|{result.PayableTotal}|{result.RuleSetVersion}|" +
            $"{result.CalculatedAtUtc:O}");

        foreach (var line in result.Lines)
        {
            builder.AppendLine(
                $"line|{line.LineId}|{line.Gross}|{line.Discount}|{line.Net}|{FormatAllocations(line.Allocations)}");
        }

        foreach (var applied in result.AppliedRules)
        {
            builder.AppendLine(
                $"applied|{applied.RuleId}|{applied.Order}|{applied.Requested}|{applied.Applied}|" +
                $"{FormatAllocations(applied.Allocations)}");
        }

        foreach (var rejected in result.RejectedRules)
        {
            builder.AppendLine($"rejected|{rejected.RuleId}|{rejected.ReasonCode}");
        }

        foreach (var diagnostic in result.Diagnostics)
        {
            builder.AppendLine(
                $"diagnostic|{diagnostic.Code}|{diagnostic.RuleId}|{diagnostic.LineId}|{diagnostic.Message}");
        }

        return builder.ToString();
    }

    public static void AssertCalculationInvariants(CalculationResult result)
    {
        Assert.Equal(result.GrossTotal - result.DiscountTotal, result.PayableTotal);
        Assert.True(result.PayableTotal >= 0m);
        Assert.Equal(result.Lines.Sum(line => line.Gross), result.GrossTotal);
        Assert.Equal(result.Lines.Sum(line => line.Discount), result.DiscountTotal);
        Assert.Equal(result.Lines.Sum(line => line.Net), result.PayableTotal);
        Assert.Equal(result.AppliedRules.Sum(rule => rule.Applied), result.DiscountTotal);

        var appliedIds = result.AppliedRules
            .Select(rule => rule.RuleId)
            .ToHashSet(StringComparer.Ordinal);

        for (var index = 0; index < result.AppliedRules.Count; index++)
        {
            var applied = result.AppliedRules[index];
            Assert.Equal(index + 1, applied.Order);
            Assert.True(applied.Requested > 0m);
            Assert.True(applied.Applied > 0m);
            Assert.True(applied.Applied <= applied.Requested);
            Assert.Equal(applied.Applied, applied.Allocations.Sum(allocation => allocation.Amount));

            foreach (var allocation in applied.Allocations)
            {
                Assert.True(allocation.Amount > 0m);
                var line = result.Lines.Single(lineResult => lineResult.LineId == allocation.LineId);
                Assert.Contains(
                    line.Allocations,
                    lineAllocation =>
                        lineAllocation.RuleId == applied.RuleId &&
                        lineAllocation.Amount == allocation.Amount);
            }
        }

        foreach (var line in result.Lines)
        {
            Assert.True(line.Gross >= 0m);
            Assert.True(line.Discount >= 0m);
            Assert.True(line.Net >= 0m);
            Assert.Equal(line.Gross, line.Discount + line.Net);
            Assert.Equal(line.Discount, line.Allocations.Sum(allocation => allocation.Amount));

            foreach (var allocation in line.Allocations)
            {
                Assert.Contains(allocation.RuleId, appliedIds);
                Assert.True(allocation.Amount > 0m);
            }
        }

        foreach (var rejected in result.RejectedRules)
        {
            Assert.DoesNotContain(rejected.RuleId, appliedIds);
            Assert.False(string.IsNullOrWhiteSpace(rejected.ReasonCode));
        }

        foreach (var diagnostic in result.Diagnostics)
        {
            Assert.False(string.IsNullOrWhiteSpace(diagnostic.Code));
            Assert.False(string.IsNullOrWhiteSpace(diagnostic.Message));
        }
    }

    private static string FormatAllocations(IReadOnlyList<LineAllocation> allocations)
    {
        return string.Join(
            ",",
            allocations.Select(allocation => $"{allocation.RuleId}:{allocation.Amount}"));
    }

    private static string FormatAllocations(IReadOnlyList<LineDiscount> allocations)
    {
        return string.Join(
            ",",
            allocations.Select(allocation => $"{allocation.LineId}:{allocation.Amount}"));
    }
}
