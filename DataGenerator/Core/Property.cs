using System.Reflection;
using Akov.DataGenerator.Core.Constants;
using Akov.DataGenerator.Core.GenerationRules;
using Akov.DataGenerator.Generators;
using Akov.DataGenerator.Metadata;
using Akov.DataGenerator.Utilities;

namespace Akov.DataGenerator.Core;

/// <summary>
/// Represents metadata about a property, including its type, nullability, and generation rules.
/// </summary>
public sealed class Property
{
    private readonly Dictionary<string, object?> _valueRules = new(DefaultValues.Values!);
    private readonly HashSet<string> _explicitRules = new();
    private readonly List<GenerationRule> _generationRules = [];
    private readonly List<GenerationRule> _elementRules = [];
    private Property? _elementProperty;
    private GeneratorBase? _customGenerator;
    private CollectionShape? _collection;

    private Property(string propertyName, Type propertyType, bool isNullable, Type parentType, string? ownerName = null)
    {
        Name = propertyName;
        Type = propertyType;
        IsNullable = isNullable;
        ParentType = parentType;
        OwnerName = ownerName ?? parentType.Name;
        IsBulk = propertyType.IsEnumerableExceptString();
        IsObject = propertyType.IsClassExceptString();
    }

    /// <summary>
    /// Gets the name of the property.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the type of the property. For <c>T?</c> value types this is the underlying type.
    /// </summary>
    public Type Type { get; }

    /// <summary>
    /// Gets the type of the parent class that defines this property.
    /// </summary>
    public Type ParentType { get; }

    /// <summary>
    /// Gets the name of the owner: the parent type name, or the scheme type name for schema-only types.
    /// </summary>
    public string OwnerName { get; }

    /// <summary>
    /// Gets a value indicating whether the property is nullable.
    /// </summary>
    public bool IsNullable { get; }

    /// <summary>
    /// Gets a value indicating whether the property represents a collection (excluding strings).
    /// </summary>
    public bool IsBulk { get; }

    /// <summary>
    /// Gets a value indicating whether the property represents a complex object (excluding strings).
    /// </summary>
    public bool IsObject { get; }

    /// <summary>
    /// Gets or sets a value indicating whether the property should be skipped while generation.
    /// </summary>
    public bool SkipGeneration { get; set; }

    /// <summary>
    /// Gets or sets a custom generator used to generate values for this property.
    /// </summary>
    public GeneratorBase? CustomGenerator
    {
        get => _customGenerator;
        set
        {
            _customGenerator = value;
            _elementProperty = null;
        }
    }

    /// <summary>
    /// Gets the rules that replace the default generation logic with a given probability.
    /// </summary>
    public IReadOnlyList<GenerationRule> GenerationRules => _generationRules;

    /// <summary>
    /// Gets the rules applied to each element when the property is a collection.
    /// </summary>
    public IReadOnlyList<GenerationRule> ElementRules => _elementRules;

    internal Func<object, GenerationContext, object?>? Constructor { get; set; }
    internal Func<object?, object?>? Decorator { get; set; }
    internal IReadOnlyCollection<string> ExplicitRules => _explicitRules;
    internal PropertyAccessor? Accessor { get; private set; }

    /// <summary>
    /// Creates a <see cref="Property"/> instance from reflection metadata.
    /// </summary>
    public static Property CreateProperty(PropertyInfo propertyInfo)
    {
        if (propertyInfo.DeclaringType is null)
            throw new ArgumentNullException(nameof(propertyInfo), $"Declaring type is null for {propertyInfo.Name}");

        bool isNullable = propertyInfo.PropertyType.IsValueType
            ? Nullable.GetUnderlyingType(propertyInfo.PropertyType) is not null
            : NullableTypeChecker.IsNullableReferenceType(propertyInfo);

        return Create(propertyInfo.Name, propertyInfo.PropertyType, isNullable, propertyInfo.DeclaringType);
    }

    /// <summary>
    /// Creates a new <see cref="Property"/> instance for an element type in a collection.
    /// </summary>
    public static Property CreateElementTypeProperty(Property property, Type elementType)
    {
        var (type, isNullable) = elementType.GetTypeOrNullableType();
        var element = new Property(property.Name, type, isNullable, property.ParentType, property.OwnerName)
        {
            CustomGenerator = property.CustomGenerator,
            SkipGeneration = property.SkipGeneration
        };

        // Count describes the collection itself; everything else describes its elements.
        foreach (var rule in property._explicitRules)
        {
            if (rule is ValueRules.MinCount or ValueRules.MaxCount)
                continue;
            element.SetValueRule(rule, property._valueRules[rule]);
        }

        element._generationRules.AddRange(property._elementRules);
        return element;
    }

    internal static Property Create(string name, Type declaredType, bool isNullable, Type parentType, string? ownerName = null)
    {
        var (type, isNullableValueType) = declaredType.GetTypeOrNullableType();
        return new Property(name, type, isNullable || isNullableValueType, parentType, ownerName);
    }

    internal static Property Create(PropertyAccessor accessor, Type parentType)
    {
        var property = Create(accessor.Name, accessor.Type, accessor.IsNullable, parentType);
        property.Accessor = accessor;
        return property;
    }

    /// <summary>
    /// Retrieves the value of the property rule.
    /// </summary>
    /// <param name="name">The name of the rule.</param>
    /// <returns>The value of the rule if it exists; otherwise, <c>null</c>.</returns>
    public object? GetValueRule(string name)
    {
        _valueRules.TryGetValue(name, out var value);
        return value;
    }

    /// <summary>
    /// Sets the value of the property rule.
    /// </summary>
    /// <param name="name">The name of the rule.</param>
    /// <param name="value">The value to set.</param>
    public void SetValueRule(string name, object? value)
    {
        _valueRules[name] = value;
        _explicitRules.Add(name);
        _elementProperty = null;
    }

    /// <summary>
    /// Returns true when the rule was set explicitly rather than taken from <see cref="DefaultValues"/>.
    /// </summary>
    public bool HasExplicitRule(string name) => _explicitRules.Contains(name);

    /// <summary>
    /// Adds a generation rule. The sum of all rule probabilities must not exceed 1.
    /// </summary>
    public void AddGenerationRule(GenerationRule rule) => AddRule(_generationRules, rule);

    /// <summary>
    /// Adds a generation rule applied to each element of a collection property.
    /// </summary>
    public void AddElementRule(GenerationRule rule)
    {
        AddRule(_elementRules, rule);
        _elementProperty = null;
    }

    internal void RemoveRules(Predicate<GenerationRule> match)
    {
        _generationRules.RemoveAll(match);
        _elementRules.RemoveAll(match);
        _elementProperty = null;
    }

    internal Property GetElementProperty()
        => _elementProperty ??= CreateElementTypeProperty(this, GetCollectionShape().ElementType);

    internal CollectionShape GetCollectionShape()
        => _collection ??= Accessor?.ElementType is not null && Accessor.CollectionFactory is not null
            ? new CollectionShape(Accessor.ElementType, Accessor.CollectionFactory)
            : CollectionShape.FromReflection(this);

    private void AddRule(List<GenerationRule> rules, GenerationRule rule)
    {
        if (rule.Probability is < 0 or > 1 || double.IsNaN(rule.Probability))
            throw new ArgumentException($"Probability of rule '{rule.RuleName}' should not be less than zero or greater than 1.");

        if (rules.Sum(r => r.Probability) + rule.Probability > 1 + 1e-9)
            throw new ArgumentException($"Sum of all rule probabilities for property {OwnerName}.{Name} should not be greater than 1.");

        rules.Add(rule);
    }
}
