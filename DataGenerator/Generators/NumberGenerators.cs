using Akov.DataGenerator.Core;
using Akov.DataGenerator.Core.Constants;

namespace Akov.DataGenerator.Generators;

/// <summary>
/// The base of numeric generators. <c>MinValue</c> and <c>MaxValue</c> are both inclusive for integral types.
/// </summary>
public abstract class NumberGeneratorBase<T> : GeneratorBase<T>
{
    public override T CreateRandomValue(Property property, GenerationContext context)
    {
        var minValue = property.GetValueRule(ValueRules.MinValue) ?? DefaultValues.Values[ValueRules.MinValue];
        var maxValue = property.GetValueRule(ValueRules.MaxValue) ?? DefaultValues.Values[ValueRules.MaxValue];
        return CreateRandomValue(context.Random, minValue, maxValue);
    }

    protected abstract T CreateRandomValue(Random random, object minValue, object maxValue);
}

public class IntGenerator : NumberGeneratorBase<int>
{
    protected override int CreateRandomValue(Random random, object minValue, object maxValue)
    {
        int min = Convert.ToInt32(minValue);
        int max = Convert.ToInt32(maxValue);
        return max == int.MaxValue ? random.Next(min, max) : random.Next(min, max + 1);
    }
}

public class LongGenerator : NumberGeneratorBase<long>
{
    protected override long CreateRandomValue(Random random, object minValue, object maxValue)
    {
        long min = Convert.ToInt64(minValue);
        long max = Convert.ToInt64(maxValue);
        return min + (long)(random.NextDouble() * (max - min + 1));
    }
}

public class ShortGenerator : NumberGeneratorBase<short>
{
    protected override short CreateRandomValue(Random random, object minValue, object maxValue)
        => (short)random.Next(
            Math.Max(Convert.ToInt32(minValue), short.MinValue),
            Math.Min(Convert.ToInt32(maxValue), short.MaxValue) + 1);
}

public class ByteGenerator : NumberGeneratorBase<byte>
{
    protected override byte CreateRandomValue(Random random, object minValue, object maxValue)
        => (byte)random.Next(
            Math.Max(Convert.ToInt32(minValue), byte.MinValue),
            Math.Min(Convert.ToInt32(maxValue), byte.MaxValue) + 1);
}

public class DoubleGenerator : NumberGeneratorBase<double>
{
    protected override double CreateRandomValue(Random random, object minValue, object maxValue)
    {
        double min = Convert.ToDouble(minValue);
        double max = Convert.ToDouble(maxValue);
        return min + random.NextDouble() * (max - min);
    }
}

public class FloatGenerator : NumberGeneratorBase<float>
{
    protected override float CreateRandomValue(Random random, object minValue, object maxValue)
    {
        double min = Convert.ToDouble(minValue);
        double max = Convert.ToDouble(maxValue);
        return (float)(min + random.NextDouble() * (max - min));
    }
}

public class DecimalGenerator : NumberGeneratorBase<decimal>
{
    protected override decimal CreateRandomValue(Random random, object minValue, object maxValue)
    {
        double min = Convert.ToDouble(minValue);
        double max = Convert.ToDouble(maxValue);
        return Convert.ToDecimal(min + random.NextDouble() * (max - min));
    }
}

public class BooleanGenerator : GeneratorBase<bool>
{
    public override bool CreateRandomValue(Property property, GenerationContext context)
        => context.Random.Next(0, 2) == 1;
}

public class GuidGenerator : GeneratorBase<Guid>
{
    public override Guid CreateRandomValue(Property property, GenerationContext context)
    {
        // A version 4 GUID built from the seeded random, so that seeded runs produce the same ids.
        var bytes = new byte[16];
        context.Random.NextBytes(bytes);
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }
}

public class EnumGenerator : GeneratorBase<Enum>
{
    public override Enum? CreateRandomValue(Property property, GenerationContext context)
    {
        if (!property.Type.IsEnum)
            throw new ArgumentException($"Property {property.Name} must be an enum");

        var values = Enum.GetValues(property.Type);
        return (Enum?)values.GetValue(context.Random.Next(values.Length));
    }
}
