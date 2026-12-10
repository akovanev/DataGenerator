using Akov.DataGenerator.Core;

namespace Akov.DataGenerator.Generators;

/// <summary>
/// A factory class that provides instances of <see cref="GeneratorBase"/> based on the provided property type.
/// </summary>
public class GeneratorFactory : IGeneratorFactory
{
    private static readonly EnumGenerator EnumGenerator = new();
    private Dictionary<string, GeneratorBase>? _mapping;

    /// <summary>
    /// Retrieves a generator instance based on the provided property.
    /// </summary>
    /// <exception cref="NotSupportedException">Thrown if no generator is available for the specified property type.</exception>
    public GeneratorBase Get(Property property)
    {
        if (property.CustomGenerator is not null)
            return property.CustomGenerator;

        if (property.Type.IsEnum)
            return EnumGenerator;

        var mapping = _mapping ??= GetGeneratorsMapping();

        return mapping.TryGetValue(property.Type.Name, out var value)
            ? value
            : throw new NotSupportedException(
                $"Generator for {property.Type.Name} ({property.OwnerName}.{property.Name}) is not implemented yet. " +
                "Use UseGenerator() or Ignore() for this property.");
    }

    /// <summary>
    /// Provides a dictionary mapping type names to their corresponding generators.
    /// The mapping is requested once per factory instance.
    /// </summary>
    protected virtual Dictionary<string, GeneratorBase> GetGeneratorsMapping()
        => new()
        {
            {nameof(Boolean), new BooleanGenerator()},
            {nameof(Byte), new ByteGenerator()},
            {nameof(Int16), new ShortGenerator()},
            {nameof(Int32), new IntGenerator()},
            {nameof(Int64), new LongGenerator()},
            {nameof(Single), new FloatGenerator()},
            {nameof(Double), new DoubleGenerator()},
            {nameof(Decimal), new DecimalGenerator()},
            {nameof(DateTime), new DatetimeGenerator()},
            {nameof(DateTimeOffset), new DateTimeOffsetGenerator()},
#if NET6_0_OR_GREATER
            {nameof(DateOnly), new DateOnlyGenerator()},
#endif
            {nameof(TimeSpan), new TimeSpanGenerator()},
            {nameof(Guid), new GuidGenerator()},
            {nameof(String), new StringGenerator()},
        };
}
