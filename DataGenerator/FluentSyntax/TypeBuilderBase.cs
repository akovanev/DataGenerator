using System.Reflection;
using Akov.DataGenerator.Core;
using Akov.DataGenerator.Metadata;

namespace Akov.DataGenerator.FluentSyntax;

public abstract class TypeBuilderBase
{
    protected TypeBuilderBase(Type type)
    {
        Type = type;
        TypeProperties = CreateProperties(type);
    }

    internal TypeBuilderBase(TypeBuilderBase source)
    {
        Type = source.Type;
        TypeProperties = source.TypeProperties;
    }

    internal Type Type { get; }

    internal Dictionary<string, Property> TypeProperties { get; }

    private static Dictionary<string, Property> CreateProperties(Type type)
    {
        // Abstract types cannot be created, but they can still carry rules for the properties they declare.
        if (type.IsAbstract || type.IsInterface)
            return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetIndexParameters().Length == 0)
                .GroupBy(p => p.Name)
                .ToDictionary(g => g.Key, g => Property.CreateProperty(g.First()));

        var properties = new Dictionary<string, Property>(StringComparer.Ordinal);
        foreach (var accessor in TypeAccessors.Get(type).Properties)
            properties[accessor.Name] = Property.Create(accessor, type);
        return properties;
    }
}

internal sealed class BoundTypeBuilder(Type type) : TypeBuilderBase(type);
