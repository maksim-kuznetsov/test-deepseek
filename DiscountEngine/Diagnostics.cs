namespace DiscountEngine;

public static class DiagnosticCodes
{
    public const string UnknownPromoCode = "UnknownPromoCode";
    public const string UnknownRuleType = "UnknownRuleType";
    public const string Disabled = "Disabled";
    public const string NotYetValid = "NotYetValid";
    public const string Expired = "Expired";
    public const string CurrencyMismatch = "CurrencyMismatch";
    public const string PromoCodeNotApplied = "PromoCodeNotApplied";
    public const string NotApplicable = "NotApplicable";
    public const string Capped = "Capped";
    public const string ZeroAppliedDiscount = "ZeroAppliedDiscount";
}

public static class RejectionReasons
{
    public const string Disabled = "Disabled";
    public const string NotYetValid = "NotYetValid";
    public const string Expired = "Expired";
    public const string CurrencyMismatch = "CurrencyMismatch";
    public const string PromoCodeNotApplied = "PromoCodeNotApplied";
    public const string NotApplicable = "NotApplicable";
    public const string UnknownRuleType = "UnknownRuleType";
    public const string ZeroAppliedDiscount = "ZeroAppliedDiscount";
    public const string NotSelected = "NotSelected";
    public const string ExclusiveGroupOccupied = "ExclusiveGroupOccupied";

    public static string ConflictsWith(string ruleId) => $"ConflictsWith({ruleId})";
}
