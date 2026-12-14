namespace DiscountEngine;

/// <summary>An ISO-style currency with a fixed number of minor-unit decimal digits.</summary>
public sealed record Currency
{
    public string Code { get; }

    public int DecimalDigits { get; }

    public int MinorDigits => DecimalDigits;

    public int MinorUnitDigits => DecimalDigits;

    public Currency(string code, int decimalDigits = 2)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            throw new ValidationException("Currency code is required.");
        }

        var normalizedCode = code.Trim().ToUpperInvariant();
        if (normalizedCode.Length != 3 || normalizedCode.Any(character => character is < 'A' or > 'Z'))
        {
            throw new ValidationException($"Currency code '{code}' must consist of three ASCII letters.");
        }

        if (decimalDigits is < 0 or > 4)
        {
            throw new ValidationException("A currency must have between 0 and 4 decimal digits.");
        }

        Code = normalizedCode;
        DecimalDigits = decimalDigits;
    }

    /// <summary>Rounds an amount to the currency minor unit using midpoint rounding away from zero.</summary>
    public decimal Round(decimal amount)
    {
        return decimal.Round(amount, DecimalDigits, MidpointRounding.AwayFromZero);
    }

    public decimal ToMinorUnits(decimal amount)
    {
        return amount * MinorUnitFactor;
    }

    public decimal FromMinorUnits(decimal minorUnits)
    {
        return minorUnits / MinorUnitFactor;
    }

    public bool IsAligned(decimal amount)
    {
        var minorUnits = ToMinorUnits(amount);
        return minorUnits == decimal.Truncate(minorUnits);
    }

    internal decimal MinorUnitFactor
    {
        get
        {
            var factor = 1m;
            for (var index = 0; index < DecimalDigits; index++)
            {
                factor *= 10m;
            }

            return factor;
        }
    }
}
