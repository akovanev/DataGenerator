using System.Collections.Concurrent;
using System.Globalization;

namespace Akov.DataGenerator.Metadata;

/// <summary>
/// Describes one property of a type: how to read its shape and how to assign it.
/// Emitted by the source generator for <see cref="GeneratableAttribute"/> types, or built by reflection otherwise.
/// </summary>
public sealed class PropertyAccessor
{
    /// <param name="name">The property name.</param>
    /// <param name="type">The declared property type.</param>
    /// <param name="isNullable">Whether the property accepts null.</param>
    /// <param name="setInCreate">True when the value is consumed by <see cref="TypeAccessor.Create"/> (constructor parameter, init-only or required member).</param>
    /// <param name="setter">Assigns the value after construction; null when the property cannot be assigned afterwards.</param>
    /// <param name="elementType">The element type when the property is a supported collection.</param>
    /// <param name="collectionFactory">Builds the collection from generated items.</param>
    public PropertyAccessor(
        string name,
        Type type,
        bool isNullable,
        bool setInCreate,
        Action<object, object?>? setter,
        Type? elementType = null,
        Func<object?[], object>? collectionFactory = null)
    {
        Name = name;
        Type = type;
        IsNullable = isNullable;
        SetInCreate = setInCreate;
        Setter = setter;
        ElementType = elementType;
        CollectionFactory = collectionFactory;
    }

    public string Name { get; }
    public Type Type { get; }
    public bool IsNullable { get; }
    public bool SetInCreate { get; }
    public Action<object, object?>? Setter { get; }
    public Type? ElementType { get; }
    public Func<object?[], object>? CollectionFactory { get; }
}

/// <summary>
/// Describes how to create and populate instances of a type without per-object reflection.
/// </summary>
public sealed class TypeAccessor
{
    /// <summary>
    /// Marks a value that was not generated (ignored property). Such values keep the type's own default.
    /// </summary>
    public static readonly object Skipped = new();

    /// <param name="type">The described type.</param>
    /// <param name="properties">The generatable properties.</param>
    /// <param name="create">Creates an instance from values aligned with <paramref name="properties"/>.</param>
    /// <param name="isGenerated">True when emitted by the source generator.</param>
    public TypeAccessor(Type type, IReadOnlyList<PropertyAccessor> properties, Func<object?[], object> create, bool isGenerated = true)
    {
        Type = type;
        Properties = properties;
        Create = create;
        IsGenerated = isGenerated;
    }

    public Type Type { get; }
    public IReadOnlyList<PropertyAccessor> Properties { get; }
    public Func<object?[], object> Create { get; }
    public bool IsGenerated { get; }

    /// <summary>
    /// Converts a generated value to <typeparamref name="T"/>. Skipped and null values become <c>default</c>.
    /// </summary>
    public static T Arg<T>(object? value)
    {
        if (value is null || ReferenceEquals(value, Skipped)) return default!;
        if (value is T typed) return typed;
        return (T)Coerce(value, typeof(T))!;
    }

    public static T[] ToArray<T>(object?[] items)
    {
        var result = new T[items.Length];
        for (int i = 0; i < items.Length; i++) result[i] = Arg<T>(items[i]);
        return result;
    }

    public static List<T> ToList<T>(object?[] items)
    {
        var result = new List<T>(items.Length);
        foreach (var item in items) result.Add(Arg<T>(item));
        return result;
    }

    public static HashSet<T> ToHashSet<T>(object?[] items)
    {
        var result = new HashSet<T>();
        foreach (var item in items) result.Add(Arg<T>(item));
        return result;
    }

    /// <summary>
    /// Converts a value produced by a rule, a predefined collection or a JSON scheme to the target type.
    /// </summary>
    public static object? Coerce(object? value, Type targetType)
    {
        if (value is null || ReferenceEquals(value, Skipped)) return value;

        var type = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (type.IsInstanceOfType(value)) return value;

        if (type.IsEnum)
            return value is string name
                ? Enum.Parse(type, name, ignoreCase: true)
                : Enum.ToObject(type, Convert.ChangeType(value, Enum.GetUnderlyingType(type), CultureInfo.InvariantCulture));

        if (value is string text)
        {
            if (type == typeof(Guid)) return Guid.Parse(text);
            if (type == typeof(DateTimeOffset)) return DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
            if (type == typeof(TimeSpan)) return TimeSpan.Parse(text, CultureInfo.InvariantCulture);
#if NET6_0_OR_GREATER
            if (type == typeof(DateOnly)) return DateOnly.Parse(text, CultureInfo.InvariantCulture);
#endif
        }

        if (value is DateTime dateTime)
        {
            if (type == typeof(DateTimeOffset)) return new DateTimeOffset(DateTime.SpecifyKind(dateTime, DateTimeKind.Utc));
#if NET6_0_OR_GREATER
            if (type == typeof(DateOnly)) return DateOnly.FromDateTime(dateTime);
#endif
        }

        if (value is IConvertible && typeof(IConvertible).IsAssignableFrom(type))
            return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);

        return value;
    }
}

/// <summary>
/// The registry of type accessors. Source-generated accessors register themselves here;
/// other types get a cached reflection-based accessor on first use.
/// </summary>
public static class TypeAccessors
{
    private static readonly ConcurrentDictionary<Type, TypeAccessor> Accessors = new();

    /// <summary>
    /// Registers an accessor, replacing any accessor already known for the type.
    /// </summary>
    public static void Register(TypeAccessor accessor)
        => Accessors[accessor.Type] = accessor;

    /// <summary>
    /// Gets the accessor for the type, building a reflection-based one if none is registered.
    /// </summary>
    public static TypeAccessor Get(Type type)
        => Accessors.GetOrAdd(type, ReflectionAccessorFactory.Create);
}
