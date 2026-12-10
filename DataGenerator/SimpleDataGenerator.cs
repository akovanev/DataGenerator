using System.Collections.Concurrent;
using Akov.DataGenerator.Core;
using Akov.DataGenerator.Core.Constants;
using Akov.DataGenerator.Core.GenerationRules;
using Akov.DataGenerator.FluentSyntax;
using Akov.DataGenerator.Generators;
using Akov.DataGenerator.Metadata;
using Akov.DataGenerator.Randoms;
using Akov.DataGenerator.Schema;
using Akov.DataGenerator.Templates;

namespace Akov.DataGenerator;

/// <summary>
/// Generates random data for a given type using the rules of a <see cref="DataScheme"/>.
/// </summary>
/// <remarks>
/// A generator is reproducible: the same seed, scheme and library version produce the same sequence of objects.
/// Each top-level call uses its own random derived from the seed and the call index, so the generator is safe
/// to use from several threads; the n-th call always produces the same object.
/// </remarks>
public class SimpleDataGenerator
{
    private readonly DataScheme _dataScheme;
    private readonly IGeneratorFactory _generatorFactory;
    private readonly IRandomFactory _randomFactory;
    private readonly TemplateEngine _templates;
    private readonly bool _inferFromNames;
    private readonly int _maxRecursionDepth;
    private readonly ConcurrentDictionary<Type, TypePlan> _plans = new();
    private readonly ConcurrentDictionary<string, RecordPlan> _recordPlans = new(StringComparer.Ordinal);
    private long _calls;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimpleDataGenerator"/> class.
    /// </summary>
    /// <param name="scheme">The data scheme to use for property lookups (optional).</param>
    /// <param name="options">The generator settings (optional).</param>
    public SimpleDataGenerator(DataScheme? scheme = null, DataGeneratorOptions? options = null)
    {
        options ??= new DataGeneratorOptions();

        _dataScheme = scheme ?? new DataScheme();
        _generatorFactory = options.GeneratorFactory ?? new GeneratorFactory();
        _randomFactory = options.RandomFactory ?? new SeededRandomFactory();
        _inferFromNames = options.InferFromPropertyNames;
        _maxRecursionDepth = Math.Max(1, options.MaxRecursionDepth);
        Seed = options.Seed ?? SeedMixer.NewSeed();

        var providers = new List<ITemplateValueProvider> { ResourceValueProvider.Instance };
        if (options.AllowFileTemplates) providers.Add(new FileValueProvider(options.FileReadConfig));
        providers.AddRange(options.TemplateProviders);
        _templates = new TemplateEngine(providers);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SimpleDataGenerator"/> class with a seed.
    /// </summary>
    /// <param name="scheme">The data scheme to use for property lookups.</param>
    /// <param name="seed">The seed. The same seed and scheme produce the same data.</param>
    public SimpleDataGenerator(DataScheme? scheme, int seed)
        : this(scheme, new DataGeneratorOptions { Seed = seed })
    {
    }

    /// <summary>
    /// The seed of this generator. Log it to be able to replay a run.
    /// </summary>
    public int Seed { get; }

    /// <summary>
    /// Generates an instance of the specified type with randomly generated values for its properties.
    /// </summary>
    /// <typeparam name="T">The type of the object to generate.</typeparam>
    public T GenerateForType<T>()
        => (T)GenerateObject(typeof(T), CreateContext(typeof(T).Name, collectReport: false));

    /// <summary>
    /// Generates several instances. Equivalent to calling <see cref="GenerateForType{T}()"/> <paramref name="count"/> times.
    /// </summary>
    public List<T> GenerateForType<T>(int count)
    {
        var result = new List<T>(count);
        for (int i = 0; i < count; i++) result.Add(GenerateForType<T>());
        return result;
    }

    /// <summary>
    /// Generates an instance and reports which rules (nulls, edge cases, custom rules) replaced default values, and where.
    /// </summary>
    public GenerationResult<T> GenerateWithReport<T>()
    {
        var context = CreateContext(typeof(T).Name, collectReport: true);
        var value = (T)GenerateObject(typeof(T), context);
        return new GenerationResult<T>(value, context.Seed, context.FiredRules);
    }

    /// <summary>
    /// Generates a record for a type that is defined only in a JSON scheme. Nested types become nested
    /// dictionaries and arrays become lists.
    /// </summary>
    /// <param name="typeName">The type name as written in the scheme.</param>
    public Dictionary<string, object?> GenerateRecord(string typeName)
        => GenerateRecord(typeName, CreateContext(typeName, collectReport: false));

    /// <summary>
    /// Generates several records. Equivalent to calling <see cref="GenerateRecord(string)"/> <paramref name="count"/> times.
    /// </summary>
    public List<Dictionary<string, object?>> GenerateRecords(string typeName, int count)
    {
        var result = new List<Dictionary<string, object?>>(count);
        for (int i = 0; i < count; i++) result.Add(GenerateRecord(typeName));
        return result;
    }

    /// <summary>
    /// Generates a record and reports which rules replaced default values, and where.
    /// </summary>
    public GenerationResult<Dictionary<string, object?>> GenerateRecordWithReport(string typeName)
    {
        var context = CreateContext(typeName, collectReport: true);
        var value = GenerateRecord(typeName, context);
        return new GenerationResult<Dictionary<string, object?>>(value, context.Seed, context.FiredRules);
    }

    private GenerationContext CreateContext(string rootName, bool collectReport)
    {
        long index = Interlocked.Increment(ref _calls) - 1;
        int seed = SeedMixer.Derive(Seed, index);
        var context = new GenerationContext(_randomFactory.Create(seed), seed, _templates, collectReport);
        context.Push(rootName, -1);
        return context;
    }

    // ---------------------------------------------------------------- typed objects

    private object GenerateObject(Type type, GenerationContext context)
    {
        var plan = GetPlan(type);
        var accessor = plan.Accessor;
        var properties = plan.Properties;
        var values = new object?[properties.Length];
        bool hasCalculated = false;

        context.Enter(plan.Key);
        try
        {
            for (int i = 0; i < properties.Length; i++)
            {
                var property = properties[i];
                if (property.SkipGeneration || property.Constructor is not null)
                {
                    values[i] = TypeAccessor.Skipped;
                    hasCalculated |= !property.SkipGeneration;
                    continue;
                }

                context.Push(property.Name, -1);
                values[i] = GenerateValue(property, context);
                context.Pop();
            }

            var obj = Create(accessor, values);
            if (!hasCalculated) return obj;

            // Calculated properties see the object with all generated values in place.
            bool recreate = false;
            for (int i = 0; i < properties.Length; i++)
            {
                var property = properties[i];
                if (property.SkipGeneration || property.Constructor is null) continue;

                context.Push(property.Name, -1);
                object? value = property.Constructor(obj, context);
                if (property.Decorator is not null) value = property.Decorator(value);
                context.Pop();

                values[i] = value;
                var setter = accessor.Properties[i].Setter;
                if (setter is not null) setter(obj, value);
                else recreate = true;
            }

            // A calculated property that can only be assigned at creation (constructor parameter, init-only).
            return recreate ? Create(accessor, values) : obj;
        }
        finally
        {
            context.Leave(plan.Key);
        }
    }

    private static object Create(TypeAccessor accessor, object?[] values)
    {
        var obj = accessor.Create(values);
        var properties = accessor.Properties;
        for (int i = 0; i < properties.Count; i++)
        {
            var property = properties[i];
            if (property.SetInCreate || property.Setter is null || ReferenceEquals(values[i], TypeAccessor.Skipped)) continue;
            property.Setter(obj, values[i]);
        }

        return obj;
    }

    private TypePlan GetPlan(Type type)
    {
        int version = _dataScheme.Version;
        if (_plans.TryGetValue(type, out var plan) && plan.SchemeVersion == version) return plan;

        var accessor = TypeAccessors.Get(type);
        var properties = new Property[accessor.Properties.Count];
        for (int i = 0; i < properties.Length; i++)
            properties[i] = FindConfigured(type, accessor.Properties[i].Name) ?? Property.Create(accessor.Properties[i], type);

        plan = new TypePlan(accessor, properties, type.FullName ?? type.Name, version);
        _plans[type] = plan;
        return plan;
    }

    private Property? FindConfigured(Type type, string propertyName)
    {
        // Rules configured for a base type apply to the types derived from it.
        for (var current = type; current is not null && current != typeof(object); current = current.BaseType)
        {
            var property = _dataScheme.LookupFor(current, propertyName);
            if (property is not null) return property;
        }

        return null;
    }

    private object? GenerateValue(Property property, GenerationContext context)
    {
        object? value;
        var rule = PickRule(property.GenerationRules, context.Random);
        if (rule is not null)
        {
            value = rule.CreateValue(property, context);
            context.ReportRule(rule.RuleName, value);
        }
        else
        {
            value = GenerateDefault(property, context);
        }

        return property.Decorator is null ? value : property.Decorator(value);
    }

    private object? GenerateDefault(Property property, GenerationContext context)
    {
        if (property.IsBulk)
            return GenerateCollection(property, context);

        if (property.IsObject && property.CustomGenerator is null)
        {
            string key = property.Type.FullName ?? property.Type.Name;
            return context.GetDepth(key) >= _maxRecursionDepth ? null : GenerateObject(property.Type, context);
        }

        return GenerateScalar(property, context);
    }

    private object GenerateCollection(Property property, GenerationContext context)
    {
        var shape = property.GetCollectionShape();
        var element = property.GetElementProperty();
        int count = NextCount(property, context.Random);

        if (element.IsObject && !element.IsBulk && element.CustomGenerator is null &&
            context.GetDepth(element.Type.FullName ?? element.Type.Name) >= _maxRecursionDepth)
            count = 0;

        var items = new object?[count];
        for (int i = 0; i < count; i++)
        {
            context.Push(null, i);
            items[i] = GenerateValue(element, context);
            context.Pop();
        }

        return shape.Factory(items);
    }

    private object? GenerateScalar(Property property, GenerationContext context)
        => ResolveGenerator(property).CreateBoxedRandomValue(property, context);

    private GeneratorBase ResolveGenerator(Property property)
    {
        if (property.CustomGenerator is null && _inferFromNames && property.Type == typeof(string) &&
            !property.HasExplicitRule(ValueRules.Template))
        {
            var inferred = NameInference.For(property);
            if (inferred is not null) return inferred;
        }

        return _generatorFactory.Get(property);
    }

    private static int NextCount(Property property, Random random)
    {
        int min = Convert.ToInt32(property.GetValueRule(ValueRules.MinCount) ?? DefaultValues.Values[ValueRules.MinCount]);
        int max = Convert.ToInt32(property.GetValueRule(ValueRules.MaxCount) ?? DefaultValues.Values[ValueRules.MaxCount]);
        if (max < min) max = min;
        return random.Next(min, max + 1);
    }

    private static GenerationRule? PickRule(IReadOnlyList<GenerationRule> rules, Random random)
    {
        if (rules.Count == 0) return null;

        double total = 0;
        for (int i = 0; i < rules.Count; i++) total += rules[i].Probability;

        // [0, 1 - total) keeps the default generation; the rules share the rest in declaration order.
        double value = random.NextDouble();
        double threshold = 1 - total;
        if (value < threshold) return null;

        for (int i = 0; i < rules.Count; i++)
        {
            threshold += rules[i].Probability;
            if (value < threshold) return rules[i];
        }

        return null;
    }

    // ---------------------------------------------------------------- scheme-only records

    private Dictionary<string, object?> GenerateRecord(string typeName, GenerationContext context)
    {
        var plan = GetRecordPlan(typeName);
        var record = new Dictionary<string, object?>(plan.Properties.Length, StringComparer.Ordinal);

        context.Enter(plan.Key);
        try
        {
            foreach (var property in plan.Properties)
            {
                if (property.Rules.SkipGeneration) continue;

                context.Push(property.Name, -1);
                record[property.Name] = GenerateRecordValue(property, context);
                context.Pop();
            }
        }
        finally
        {
            context.Leave(plan.Key);
        }

        return record;
    }

    private object? GenerateRecordValue(RecordProperty property, GenerationContext context)
    {
        var rule = PickRule(property.Rules.GenerationRules, context.Random);
        if (rule is not null)
        {
            object? value = rule.CreateValue(property.Rules, context);
            context.ReportRule(rule.RuleName, value);
            return value;
        }

        if (!property.IsArray)
            return GenerateRecordItem(property, property.Rules, context);

        int count = NextCount(property.Rules, context.Random);
        if (property.ReferenceType is not null && context.GetDepth(RecordKey(property.ReferenceType)) >= _maxRecursionDepth)
            count = 0;

        var items = new List<object?>(count);
        for (int i = 0; i < count; i++)
        {
            context.Push(null, i);
            var elementRule = PickRule(property.Element!.GenerationRules, context.Random);
            if (elementRule is not null)
            {
                object? value = elementRule.CreateValue(property.Element, context);
                context.ReportRule(elementRule.RuleName, value);
                items.Add(value);
            }
            else
            {
                items.Add(GenerateRecordItem(property, property.Element, context));
            }
            context.Pop();
        }

        return items;
    }

    private object? GenerateRecordItem(RecordProperty property, Property rules, GenerationContext context)
    {
        if (property.ReferenceType is null)
            return GenerateScalar(rules, context);

        return context.GetDepth(RecordKey(property.ReferenceType)) >= _maxRecursionDepth
            ? null
            : GenerateRecord(property.ReferenceType, context);
    }

    private RecordPlan GetRecordPlan(string typeName)
        => _recordPlans.GetOrAdd(typeName, name =>
        {
            if (!_dataScheme.Definitions.TryGetValue(name, out var definition))
                throw new ArgumentException(
                    $"Type '{name}' is not defined in the scheme. Defined types: {string.Join(", ", _dataScheme.DefinedTypeNames)}.");

            var properties = new List<RecordProperty>();
            foreach (var pair in definition.Properties)
            {
                string typeText = pair.Value.Type ?? "string";
                bool isArray = typeText.EndsWith("[]", StringComparison.Ordinal);
                string itemTypeName = isArray ? typeText.Substring(0, typeText.Length - 2).Trim() : typeText.Trim();

                var scalarType = ScalarTypes.Find(itemTypeName);
                string? referenceType = null;
                if (scalarType is null)
                {
                    if (!_dataScheme.Definitions.ContainsKey(itemTypeName))
                        throw new ArgumentException(
                            $"Unknown type '{itemTypeName}' of property {name}.{pair.Key}. " +
                            $"Scalar types: {string.Join(", ", ScalarTypes.Names)}. Scheme types: {string.Join(", ", _dataScheme.DefinedTypeNames)}.");
                    referenceType = itemTypeName;
                }

                var rules = Property.Create(pair.Key, scalarType ?? typeof(object), isNullable: true, typeof(object), ownerName: name);
                PropertyDefinitionBinder.Apply(rules, pair.Value, _dataScheme.JsonOptions, edgeCasesAsElements: isArray);

                var element = isArray ? Property.CreateElementTypeProperty(rules, rules.Type) : null;
                properties.Add(new RecordProperty(pair.Key, rules, isArray, referenceType, element));
            }

            return new RecordPlan(RecordKey(name), properties.ToArray());
        });

    private static string RecordKey(string typeName) => "record:" + typeName;

    private sealed class TypePlan(TypeAccessor accessor, Property[] properties, string key, int schemeVersion)
    {
        public TypeAccessor Accessor { get; } = accessor;
        public Property[] Properties { get; } = properties;
        public string Key { get; } = key;
        public int SchemeVersion { get; } = schemeVersion;
    }

    private sealed class RecordPlan(string key, RecordProperty[] properties)
    {
        public string Key { get; } = key;
        public RecordProperty[] Properties { get; } = properties;
    }

    private sealed class RecordProperty(string name, Property rules, bool isArray, string? referenceType, Property? element)
    {
        public string Name { get; } = name;
        public Property Rules { get; } = rules;
        public bool IsArray { get; } = isArray;
        public string? ReferenceType { get; } = referenceType;
        public Property? Element { get; } = element;
    }
}
