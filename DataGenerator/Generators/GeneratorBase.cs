using Akov.DataGenerator.Core;

namespace Akov.DataGenerator.Generators;

/// <summary>
/// The base class for generators that create random values for properties of various types.
/// </summary>
public abstract class GeneratorBase
{
    /// <summary>
    /// Creates a boxed random value for the specified property.
    /// </summary>
    /// <param name="property">The property for which the random value is being generated.</param>
    /// <param name="context">The generation context. Take all randomness from <see cref="GenerationContext.Random"/>.</param>
    public abstract object? CreateBoxedRandomValue(Property property, GenerationContext context);
}

/// <summary>
/// A base class for generators that create random values of a specific type <typeparamref name="T"/>.
/// </summary>
/// <typeparam name="T">The type of value the generator will create.</typeparam>
public abstract class GeneratorBase<T> : GeneratorBase
{
    /// <summary>
    /// Creates a random value of type <typeparamref name="T"/> for the specified property.
    /// </summary>
    /// <param name="property">The property for which the random value is being generated.</param>
    /// <param name="context">The generation context. Take all randomness from <see cref="GenerationContext.Random"/>.</param>
    public abstract T? CreateRandomValue(Property property, GenerationContext context);

    /// <inheritdoc />
    public override object? CreateBoxedRandomValue(Property property, GenerationContext context)
        => CreateRandomValue(property, context);
}
