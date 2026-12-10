using Akov.DataGenerator.Core;
using Akov.DataGenerator.Core.Constants;
using Akov.DataGenerator.Core.GenerationRules;
using Akov.DataGenerator.EdgeCases;
using Akov.DataGenerator.Generators;

namespace Akov.DataGenerator.Schema;

/// <summary>
/// Converts between <see cref="PropertyDefinition"/> and the rules of a <see cref="Property"/>.
/// </summary>
internal static class PropertyDefinitionBinder
{
    private static readonly Dictionary<string, GeneratorBase> BuiltInGenerators = new(StringComparer.OrdinalIgnoreCase)
    {
        ["email"] = new EmailGenerator(),
        ["phone"] = new PhoneGenerator(),
        ["ip"] = new IpGenerator(),
    };

    private static readonly string[] MappedRules =
    [
        ValueRules.MinValue, ValueRules.MaxValue, ValueRules.MinCount, ValueRules.MaxCount, ValueRules.MinDateValue,
        ValueRules.MaxDateValue, ValueRules.MinLength, ValueRules.MaxLength, ValueRules.PhoneMask, ValueRules.Template, ValueRules.Set
    ];

    public static IEnumerable<string> GeneratorNames => BuiltInGenerators.Keys;

    public static void Apply(Property property, PropertyDefinition definition, SchemeJsonOptions options, bool? edgeCasesAsElements = null)
    {
        if (definition.Ignore) property.SkipGeneration = true;
        if (definition.Min is not null) property.SetValueRule(ValueRules.MinValue, definition.Min.Value);
        if (definition.Max is not null) property.SetValueRule(ValueRules.MaxValue, definition.Max.Value);
        if (definition.MinCount is not null) property.SetValueRule(ValueRules.MinCount, definition.MinCount.Value);
        if (definition.MaxCount is not null) property.SetValueRule(ValueRules.MaxCount, definition.MaxCount.Value);
        if (definition.MinDate is not null) property.SetValueRule(ValueRules.MinDateValue, definition.MinDate.Value);
        if (definition.MaxDate is not null) property.SetValueRule(ValueRules.MaxDateValue, definition.MaxDate.Value);
        if (definition.MinLength is not null) property.SetValueRule(ValueRules.MinLength, definition.MinLength.Value);
        if (definition.MaxLength is not null) property.SetValueRule(ValueRules.MaxLength, definition.MaxLength.Value);
        if (definition.PhoneMask is not null) property.SetValueRule(ValueRules.PhoneMask, definition.PhoneMask);
        if (definition.Template is not null) property.SetValueRule(ValueRules.Template, definition.Template);

        if (definition.Rules is not null)
            foreach (var rule in definition.Rules)
                property.SetValueRule(rule.Key, rule.Value);

        if (definition.Generator is not null)
            property.CustomGenerator = FindGenerator(definition.Generator, options)
                ?? throw new ArgumentException(
                    $"Unknown generator '{definition.Generator}' for property {property.OwnerName}.{property.Name}. " +
                    $"Known generators: {string.Join(", ", BuiltInGenerators.Keys.Concat(options.Generators.Keys))}.");

        if (definition.OneOf is not null) PropertyConfigurator.FromCollection(property, definition.OneOf);
        if (definition.Nullable is not null) PropertyConfigurator.Nullable(property, definition.Nullable.Value);

        if (definition.EdgeCases is not null)
        {
            var packs = definition.EdgeCases.Packs
                .Select(name => options.EdgeCasePacks.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                                ?? EdgeCasePack.Find(name)
                                ?? throw new ArgumentException(
                                    $"Unknown edge-case pack '{name}' for property {property.OwnerName}.{property.Name}. " +
                                    $"Known packs: {string.Join(", ", EdgeCasePack.All.Select(p => p.Name).Concat(options.EdgeCasePacks.Select(p => p.Name)))}."))
                .ToList();
            PropertyConfigurator.EdgeCases(property, definition.EdgeCases.Probability, packs, edgeCasesAsElements);
        }
    }

    public static PropertyDefinition Extract(Property property, SchemeJsonOptions options, List<string> notSerializable)
    {
        var definition = new PropertyDefinition { Ignore = property.SkipGeneration };
        string owner = $"{property.OwnerName}.{property.Name}";

        if (property.HasExplicitRule(ValueRules.MinValue)) definition.Min = Convert.ToDouble(property.GetValueRule(ValueRules.MinValue));
        if (property.HasExplicitRule(ValueRules.MaxValue)) definition.Max = Convert.ToDouble(property.GetValueRule(ValueRules.MaxValue));
        if (property.HasExplicitRule(ValueRules.MinCount)) definition.MinCount = Convert.ToInt32(property.GetValueRule(ValueRules.MinCount));
        if (property.HasExplicitRule(ValueRules.MaxCount)) definition.MaxCount = Convert.ToInt32(property.GetValueRule(ValueRules.MaxCount));
        if (property.HasExplicitRule(ValueRules.MinDateValue)) definition.MinDate = Convert.ToDateTime(property.GetValueRule(ValueRules.MinDateValue));
        if (property.HasExplicitRule(ValueRules.MaxDateValue)) definition.MaxDate = Convert.ToDateTime(property.GetValueRule(ValueRules.MaxDateValue));
        if (property.HasExplicitRule(ValueRules.MinLength)) definition.MinLength = Convert.ToInt32(property.GetValueRule(ValueRules.MinLength));
        if (property.HasExplicitRule(ValueRules.MaxLength)) definition.MaxLength = Convert.ToInt32(property.GetValueRule(ValueRules.MaxLength));
        if (property.HasExplicitRule(ValueRules.PhoneMask)) definition.PhoneMask = property.GetValueRule(ValueRules.PhoneMask)?.ToString();
        if (property.HasExplicitRule(ValueRules.Template)) definition.Template = property.GetValueRule(ValueRules.Template)?.ToString();

        if (PropertyConfigurator.IsSetGenerator(property.CustomGenerator) && property.GetValueRule(ValueRules.Set) is object?[] set)
        {
            definition.OneOf = [];
            foreach (var value in set)
            {
                if (TryToJsonValue(value, out var jsonValue)) definition.OneOf.Add(jsonValue);
                else notSerializable.Add($"{owner}: predefined value of type {value!.GetType().Name}");
            }
        }
        else if (property.CustomGenerator is not null)
        {
            string? name = FindGeneratorName(property.CustomGenerator, options);
            if (name is not null) definition.Generator = name;
            else notSerializable.Add($"{owner}: custom generator {property.CustomGenerator.GetType().Name} (name it in SchemeJsonOptions.Generators)");
        }

        foreach (var rule in property.ExplicitRules)
        {
            if (Array.IndexOf(MappedRules, rule) >= 0) continue;
            var value = property.GetValueRule(rule);
            if (value is null) continue;
            if (TryToJsonValue(value, out var jsonValue)) (definition.Rules ??= new(StringComparer.Ordinal))[rule] = jsonValue;
            else notSerializable.Add($"{owner}: value rule '{rule}' of type {value.GetType().Name}");
        }

        foreach (var rule in property.GenerationRules.Concat(property.ElementRules))
        {
            if (rule.RuleName == InternalRuleNames.WithNulls)
            {
                definition.Nullable = rule.Probability;
            }
            else if (rule.EdgeCasePack is not null)
            {
                bool known = EdgeCasePack.Find(rule.EdgeCasePack.Name) == rule.EdgeCasePack ||
                             options.EdgeCasePacks.Contains(rule.EdgeCasePack);
                if (!known)
                {
                    notSerializable.Add($"{owner}: custom edge-case pack '{rule.EdgeCasePack.Name}' (add it to SchemeJsonOptions.EdgeCasePacks)");
                    continue;
                }

                definition.EdgeCases ??= new EdgeCasesDefinition();
                definition.EdgeCases.Probability += rule.Probability;
                definition.EdgeCases.Packs.Add(rule.EdgeCasePack.Name);
            }
            else
            {
                notSerializable.Add($"{owner}: generation rule '{rule.RuleName}'");
            }
        }

        if (definition.EdgeCases is not null)
            definition.EdgeCases.Probability = Math.Round(definition.EdgeCases.Probability, 12);

        if (property.Constructor is not null) notSerializable.Add($"{owner}: calculated property (Construct)");
        if (property.Decorator is not null) notSerializable.Add($"{owner}: decorator (Decorate)");

        return definition;
    }

    private static GeneratorBase? FindGenerator(string name, SchemeJsonOptions options)
        => options.Generators.TryGetValue(name, out var custom) ? custom
            : BuiltInGenerators.TryGetValue(name, out var builtIn) ? builtIn
            : null;

    private static string? FindGeneratorName(GeneratorBase generator, SchemeJsonOptions options)
    {
        foreach (var pair in options.Generators)
            if (ReferenceEquals(pair.Value, generator) || pair.Value.GetType() == generator.GetType())
                return pair.Key;

        foreach (var pair in BuiltInGenerators)
            if (pair.Value.GetType() == generator.GetType())
                return pair.Key;

        return null;
    }

    private static bool TryToJsonValue(object? value, out object? jsonValue)
    {
        switch (value)
        {
            case null or string or bool:
                jsonValue = value;
                return true;
            case sbyte or byte or short or ushort or int or uint or long:
                jsonValue = Convert.ToInt64(value);
                return true;
            case float or double or decimal:
                jsonValue = Convert.ToDouble(value);
                return true;
            case Enum or Guid:
                jsonValue = value.ToString();
                return true;
            default:
                jsonValue = null;
                return false;
        }
    }
}
