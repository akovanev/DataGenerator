using Akov.DataGenerator.Core;
using Akov.DataGenerator.Core.Constants;

namespace Akov.DataGenerator.Generators;

public abstract class DateTimeGeneratorBase<T> : GeneratorBase<T>
{
    public override T CreateRandomValue(Property property, GenerationContext context)
    {
        var min = Convert.ToDateTime(property.GetValueRule(ValueRules.MinDateValue) ??
                                     DefaultValues.Values[ValueRules.MinDateValue]);
        var max = Convert.ToDateTime(property.GetValueRule(ValueRules.MaxDateValue) ??
                                     DefaultValues.Values[ValueRules.MaxDateValue]);

        long range = (max - min).Ticks;
        long randomTicks = (long)(context.Random.NextDouble() * range);
        return CreateRandomValue(min, randomTicks);
    }

    /// <summary>
    /// Creates the value from the range start and a random offset. The result must not depend on the machine time zone.
    /// </summary>
    protected abstract T CreateRandomValue(DateTime min, long ticks);
}

public class DatetimeGenerator : DateTimeGeneratorBase<DateTime>
{
    protected override DateTime CreateRandomValue(DateTime min, long ticks)
        => min.AddTicks(ticks);
}

public class DateTimeOffsetGenerator : DateTimeGeneratorBase<DateTimeOffset>
{
    protected override DateTimeOffset CreateRandomValue(DateTime min, long ticks)
        => new DateTimeOffset(DateTime.SpecifyKind(min, DateTimeKind.Utc)).AddTicks(ticks);
}

#if NET6_0_OR_GREATER
public class DateOnlyGenerator : DateTimeGeneratorBase<DateOnly>
{
    protected override DateOnly CreateRandomValue(DateTime min, long ticks)
        => DateOnly.FromDateTime(min.AddTicks(ticks));
}
#endif

public class TimeSpanGenerator : GeneratorBase<TimeSpan>
{
    public override TimeSpan CreateRandomValue(Property property, GenerationContext context)
        => TimeSpan.FromSeconds(context.Random.Next(0, 24 * 60 * 60));
}
