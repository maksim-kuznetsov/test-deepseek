namespace DiscountEngine;

public interface IDiscountEngine
{
    CalculationResult Calculate(Cart cart, RuleSnapshot snapshot, DateTime asOf);
}
