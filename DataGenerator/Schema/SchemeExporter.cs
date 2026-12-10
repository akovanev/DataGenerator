using Akov.DataGenerator.Core;
using Akov.DataGenerator.FluentSyntax;
using Akov.DataGenerator.Metadata;

namespace Akov.DataGenerator.Schema;

internal static class SchemeExporter
{
    public static string Export(DataScheme scheme, SchemeJsonOptions options)
    {
        var notSerializable = new List<string>();
        var result = new List<KeyValuePair<string, TypeDefinition>>();
        var names = new Dictionary<Type, string>();
        var queue = new Queue<Type>();

        void Enqueue(Type type)
        {
            if (names.ContainsKey(type)) return;
            names[type] = names.Values.Contains(type.Name) ? type.FullName ?? type.Name : type.Name;
            queue.Enqueue(type);
        }

        foreach (var builder in scheme.TypeBuilders.OrderBy(b => b.Type.FullName, StringComparer.Ordinal))
            if (!builder.Type.IsAbstract)
                Enqueue(builder.Type);

        while (queue.Count > 0)
        {
            var type = queue.Dequeue();
            var builder = scheme.GetOrBind(type);
            var definition = new TypeDefinition();

            foreach (var accessor in TypeAccessors.Get(type).Properties)
            {
                var property = builder?.TypeProperties.GetValueOrDefault(accessor.Name) ?? Property.Create(accessor, type);
                var propertyDefinition = PropertyDefinitionBinder.Extract(property, options, notSerializable);
                propertyDefinition.Type = DescribeType(property, propertyDefinition, Enqueue, names);
                definition.Properties[accessor.Name] = propertyDefinition;
            }

            result.Add(new KeyValuePair<string, TypeDefinition>(names[type], definition));
        }

        // Types that exist only in the JSON part of the scheme are kept as they are.
        foreach (var definition in scheme.Definitions)
            if (result.All(r => r.Key != definition.Key))
                result.Add(definition);

        if (notSerializable.Count > 0 && !options.SkipCodeRules)
            throw new NotSupportedException(
                "The scheme has rules that cannot be expressed in JSON. Set SchemeJsonOptions.SkipCodeRules to leave them out:" +
                Environment.NewLine + string.Join(Environment.NewLine, notSerializable.Select(n => " - " + n)));

        return SchemeJson.Write(result);
    }

    private static string? DescribeType(Property property, PropertyDefinition definition, Action<Type> enqueue, Dictionary<Type, string> names)
    {
        var type = property.Type;
        string suffix = "";

        if (property.IsBulk)
        {
            try
            {
                type = property.GetCollectionShape().ElementType;
                type = Nullable.GetUnderlyingType(type) ?? type;
                suffix = "[]";
            }
            catch (NotSupportedException)
            {
                definition.Ignore = true;
                return null;
            }
        }

        string? scalar = ScalarTypes.NameOf(type);
        if (scalar is not null) return scalar + suffix;

        if (type.IsEnum)
        {
            if (definition.OneOf is null && definition.Generator is null)
                definition.OneOf = Enum.GetNames(type).Cast<object?>().ToList();
            return "string" + suffix;
        }

        if (type == typeof(object) && definition.OneOf is not null) return "string" + suffix;

        if (type.IsClass && !type.IsAbstract && type != typeof(object) && definition.Generator is null && definition.OneOf is null)
        {
            enqueue(type);
            return names[type] + suffix;
        }

        if (definition.Generator is not null || definition.OneOf is not null || definition.Template is not null)
            return "string" + suffix;

        definition.Ignore = true;
        return null;
    }
}
