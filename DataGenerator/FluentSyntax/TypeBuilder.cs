using System.Linq.Expressions;
using Akov.DataGenerator.Core;

namespace Akov.DataGenerator.FluentSyntax;

/// <summary>
/// Provides methods for defining and configuring properties of a type <typeparamref name="T"/>.
/// </summary>
/// <typeparam name="T">The type that the builder is constructing.</typeparam>
public class TypeBuilder<T> : TypeBuilderBase
{
    public TypeBuilder() : base(typeof(T)) { }

    internal TypeBuilder(TypeBuilderBase source) : base(source) { }

    /// <summary>
    /// Adds or configures a property for the type <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="TProperty">The type of the property being configured.</typeparam>
    /// <param name="expression">An expression that represents the property to be configured.</param>
    /// <returns>A <see cref="PropertyBuilder{T}"/> to configure additional property details.</returns>
    /// <example>
    /// <code>
    /// typeBuilder.Property(x => x.PropertyName);
    /// </code>
    /// </example>
    public PropertyBuilder<T> Property<TProperty>(Expression<Func<T, TProperty>> expression)
        => new(this, GetProperty(expression));

    /// <summary>
    /// Removes the specified property from the type configuration, ignoring it during type construction.
    /// </summary>
    /// <typeparam name="TProperty">The type of the property to ignore.</typeparam>
    /// <param name="expression">An expression that represents the property to ignore.</param>
    /// <returns>The current <see cref="TypeBuilder{T}"/> instance for method chaining.</returns>
    public TypeBuilder<T> Ignore<TProperty>(Expression<Func<T, TProperty>> expression)
    {
        GetProperty(expression).SkipGeneration = true;
        return this;
    }

    private Property GetProperty<TProperty>(Expression<Func<T, TProperty>> expression)
    {
        var body = expression.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : expression.Body;
        if (body is not MemberExpression member)
            throw new ArgumentException($"Expression '{expression}' should select a property, for example x => x.Name.");

        return TypeProperties.TryGetValue(member.Member.Name, out var property)
            ? property
            : throw new ArgumentException(
                $"Property {typeof(T).Name}.{member.Member.Name} cannot be generated: it has no setter and no matching constructor parameter.");
    }
}
