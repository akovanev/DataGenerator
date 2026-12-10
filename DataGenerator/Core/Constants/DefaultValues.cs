namespace Akov.DataGenerator.Core.Constants;

/// <summary>
/// The default settings. The values are fixed constants so that seeded runs stay reproducible over time.
/// </summary>
public static class DefaultValues
{
    public static Dictionary<string, object> Values { get; set; } = new()
    {
        { ValueRules.MinValue, 0 },
        { ValueRules.MaxValue, 1000 },
        { ValueRules.MinCount, 1 },
        { ValueRules.MaxCount, 3 },
        { ValueRules.MinDateValue, new DateTime(2020, 1, 1) },
        { ValueRules.MaxDateValue, new DateTime(2026, 1, 1) },
        { ValueRules.MinLength, 10 },
        { ValueRules.MaxLength, 20 },
        { ValueRules.PhoneMask, "+45 ## ## ## ##"}
    };
}
