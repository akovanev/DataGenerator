using Akov.DataGenerator.Core.Constants;
using Akov.DataGenerator.Core.GenerationRules;
using Akov.DataGenerator.EdgeCases;
using Akov.DataGenerator.Generators;

namespace Akov.DataGenerator.Core;

/// <summary>
/// The single implementation behind the fluent API and JSON schemes.
/// </summary>
internal static class PropertyConfigurator
{
    private static readonly SetGenerator SetGenerator = new();

    public static void FromCollection(Property property, IEnumerable<object?> collection)
    {
        var values = collection.ToArray();
        if (values.Length == 0)
            throw new ArgumentException($"The collection of values for property {property.OwnerName}.{property.Name} is empty.");

        property.SetValueRule(ValueRules.Set, values);
        property.CustomGenerator = SetGenerator;
    }

    public static bool IsSetGenerator(GeneratorBase? generator) => ReferenceEquals(generator, SetGenerator);

    public static void Nullable(Property property, double probability)
    {
        if (!property.IsNullable)
            throw new InvalidOperationException($"Property {property.Name} should be nullable.");

        property.RemoveRules(r => r.RuleName == InternalRuleNames.WithNulls);
        property.AddGenerationRule(new GenerationRule(InternalRuleNames.WithNulls, probability, (_, _) => null));
    }

    public static void EdgeCases(Property property, double probability, IReadOnlyList<EdgeCasePack> packs, bool? asElements = null)
    {
        bool elements = asElements ?? property.IsBulk;
        var valueType = elements && property.IsBulk ? property.GetCollectionShape().ElementType : property.Type;

        var selected = new List<(EdgeCasePack Pack, IReadOnlyList<object?> Values)>();
        foreach (var pack in packs.Count > 0 ? packs : EdgeCasePack.All)
        {
            var values = pack.GetValues(valueType);
            if (values.Count > 0)
                selected.Add((pack, values));
            else if (packs.Count > 0)
                throw new ArgumentException(
                    $"Edge-case pack '{pack.Name}' has no values for type {valueType.Name} of property {property.OwnerName}.{property.Name}.");
        }

        if (selected.Count == 0)
            throw new ArgumentException(
                $"No edge-case pack has values for type {valueType.Name} of property {property.OwnerName}.{property.Name}.");

        property.RemoveRules(r => r.EdgeCasePack is not null);

        foreach (var (pack, values) in selected)
        {
            var rule = new GenerationRule(
                InternalRuleNames.EdgeCasePrefix + pack.Name,
                probability / selected.Count,
                (_, context) => values[context.Random.Next(values.Count)])
            {
                EdgeCasePack = pack
            };

            if (elements) property.AddElementRule(rule);
            else property.AddGenerationRule(rule);
        }
    }
}
