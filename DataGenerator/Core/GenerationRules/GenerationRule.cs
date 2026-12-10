using Akov.DataGenerator.EdgeCases;

namespace Akov.DataGenerator.Core.GenerationRules;

/// <summary>
/// Defines a rule for generating values with an associated probability.
/// </summary>
/// <remarks>
/// The probability of the main generation flow (Pm) is calculated as:
/// Pm = 1 - Sum(Pi), where Pi represents the probability of each individual generation rule.
/// </remarks>
/// <param name="RuleName">The name identifier of the generation rule.</param>
/// <param name="Probability">The probability assigned to this rule, influencing its likelihood of being selected.</param>
/// <param name="CreateValue">
/// A function that generates the value. Use <see cref="GenerationContext.Random"/> for randomness to keep seeded runs reproducible.
/// </param>
public record GenerationRule(string RuleName, double Probability, Func<Property, GenerationContext, object?> CreateValue)
{
    /// <summary>
    /// The edge-case pack this rule was created from, if any.
    /// </summary>
    public EdgeCasePack? EdgeCasePack { get; init; }
}

internal static class InternalRuleNames
{
    public const string WithNulls = "Nulls";
    public const string EdgeCasePrefix = "EdgeCase.";
}
