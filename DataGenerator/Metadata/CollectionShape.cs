using System.Reflection;
using Akov.DataGenerator.Core;

namespace Akov.DataGenerator.Metadata;

/// <summary>
/// Describes how to build a collection property from generated items.
/// </summary>
internal sealed class CollectionShape(Type elementType, Func<object?[], object> factory)
{
    public Type ElementType { get; } = elementType;
    public Func<object?[], object> Factory { get; } = factory;

    public static CollectionShape FromReflection(Property property)
    {
        var type = property.Type;
        Type elementType;
        string helper;

        if (type.IsArray)
        {
            elementType = type.GetElementType()!;
            helper = nameof(TypeAccessor.ToArray);
        }
        else if (type.IsGenericType && type.GetGenericArguments().Length == 1)
        {
            elementType = type.GetGenericArguments()[0];
            if (type.IsAssignableFrom(typeof(List<>).MakeGenericType(elementType)))
                helper = nameof(TypeAccessor.ToList);
            else if (type.IsAssignableFrom(typeof(HashSet<>).MakeGenericType(elementType)))
                helper = nameof(TypeAccessor.ToHashSet);
            else
                throw Unsupported(property);
        }
        else
        {
            throw Unsupported(property);
        }

        var method = typeof(TypeAccessor)
            .GetMethod(helper, BindingFlags.Public | BindingFlags.Static)!
            .MakeGenericMethod(elementType);
        var factory = (Func<object?[], object>)Delegate.CreateDelegate(typeof(Func<object?[], object>), method);
        return new CollectionShape(elementType, factory);
    }

    private static NotSupportedException Unsupported(Property property)
        => new($"Collection type {property.Type.Name} of property {property.OwnerName}.{property.Name} is not supported. " +
               "Supported: arrays, List<T>, HashSet<T> and the interfaces they implement. Use Ignore() to skip the property.");
}
