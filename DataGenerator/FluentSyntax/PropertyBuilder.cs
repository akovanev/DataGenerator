using System.Linq.Expressions;
using Akov.DataGenerator.Core;
using Akov.DataGenerator.Core.GenerationRules;
using Akov.DataGenerator.EdgeCases;
using Akov.DataGenerator.Generators;

namespace Akov.DataGenerator.FluentSyntax;

/// <summary>
/// Provides a fluent API for configuring property-specific generation rules.
/// </summary>
/// <typeparam name="T">The type that owns the property being configured.</typeparam>
public class PropertyBuilder<T>(TypeBuilder<T> parent, Property property)
{
    private readonly TypeBuilder<T> _parent = parent;
    private readonly Property _property = property;

    /// <summary>
    /// Retrieves a <see cref="PropertyBuilder{T}"/> for another property of the same type.
    /// </summary>
    public PropertyBuilder<T> Property<TProperty>(Expression<Func<T, TProperty>> expression)
        => _parent.Property(expression);

    /// <summary>
    /// Excludes the specified property from processing.
    /// </summary>
    public TypeBuilder<T> Ignore<TProperty>(Expression<Func<T, TProperty>> expression)
        => _parent.Ignore(expression);

    /// <summary>
    /// Assigns a custom generator to this property and optionally configures its settings.
    /// </summary>
    /// <param name="generator">The generator instance to use.</param>
    /// <param name="settings">Optional settings for the generator, stored as a value rule named after the generator type.</param>
    public PropertyBuilder<T> UseGenerator(GeneratorBase generator, object? settings = null)
    {
        _property.CustomGenerator = generator;
        if (settings is not null)
            _property.SetValueRule(generator.GetType().Name, settings);
        return this;
    }

    /// <summary>
    /// Calculates the property from the other, already generated, properties of the same object.
    /// </summary>
    public PropertyBuilder<T> Construct(Func<T, object?> construct)
    {
        _property.Constructor = (obj, _) => construct((T)obj);
        return this;
    }

    /// <summary>
    /// Calculates the property from the other properties of the same object, with access to the seeded random
    /// and templates through the <see cref="GenerationContext"/>.
    /// </summary>
    public PropertyBuilder<T> Construct(Func<T, GenerationContext, object?> construct)
    {
        _property.Constructor = (obj, context) => construct((T)obj, context);
        return this;
    }

    /// <summary>
    /// Sets a decorator that is applied to the generated value of the property.
    /// </summary>
    /// <param name="decorator">The decorator. It receives and returns a value of type <c>object?</c>, allowing null values.</param>
    public PropertyBuilder<T> Decorate(Func<object?, object?> decorator)
    {
        _property.Decorator = decorator;
        return this;
    }

    /// <summary>
    /// Specifies that the property can be assigned null values with the given probability.
    /// </summary>
    /// <param name="probability">The probability (between 0 and 1) of the property being null.</param>
    /// <exception cref="InvalidOperationException">Thrown if the property is not nullable.</exception>
    public PropertyBuilder<T> Nullable(double probability)
    {
        PropertyConfigurator.Nullable(_property, probability);
        return this;
    }

    /// <summary>
    /// Mixes awkward values from the edge-case packs into the property with the given total probability.
    /// For a collection property the values replace individual elements.
    /// </summary>
    /// <param name="probability">The total probability of an edge case, split evenly between the packs.</param>
    /// <param name="packs">The packs to use. When empty, every built-in pack that applies to the property type is used.</param>
    /// <exception cref="ArgumentException">Thrown if a pack has no values for the property type.</exception>
    public PropertyBuilder<T> EdgeCases(double probability, params EdgeCasePack[] packs)
    {
        PropertyConfigurator.EdgeCases(_property, probability, packs);
        return this;
    }

    internal void Configure(Action<Property> configure) => configure(_property);

    /// <summary>
    /// Sets a custom value rule for the property.
    /// </summary>
    /// <param name="rule">The name of the rule.</param>
    /// <param name="settings">The settings associated with the rule.</param>
    public PropertyBuilder<T> ValueRule(string rule, object settings)
    {
        _property.SetValueRule(rule, settings);
        return this;
    }

    /// <summary>
    /// Adds a generation rule to the property with the specified name, probability, and result function.
    /// </summary>
    /// <param name="ruleName">The name of the generation rule, reported when the rule fires.</param>
    /// <param name="probability">
    /// The probability associated with this generation rule. The sum of all rule probabilities should not exceed 1.
    /// </param>
    /// <param name="getResult">A function that generates the result when the rule is applied.</param>
    public PropertyBuilder<T> GenerationRule(string ruleName, double probability, Func<Property, object?> getResult)
        => GenerationRule(ruleName, probability, (property, _) => getResult(property));

    /// <summary>
    /// Adds a generation rule whose result function receives the <see cref="GenerationContext"/>.
    /// Use <see cref="GenerationContext.Random"/> to keep seeded runs reproducible.
    /// </summary>
    public PropertyBuilder<T> GenerationRule(string ruleName, double probability, Func<Property, GenerationContext, object?> getResult)
    {
        _property.AddGenerationRule(new GenerationRule(ruleName, probability, getResult));
        return this;
    }
}
