namespace DiscountEngine;

/// <summary>Thrown when input data or a rule snapshot violates the public contract.</summary>
public sealed class ValidationException : Exception
{
    public ValidationException(string message) : base(message)
    {
    }
}

/// <summary>Thrown when an extension (a rule, a factory or a conflict resolver) breaks its contract.</summary>
public sealed class RuleContractException : Exception
{
    public RuleContractException(string message) : base(message)
    {
    }
}
