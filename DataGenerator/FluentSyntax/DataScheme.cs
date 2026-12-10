using System.Collections.Concurrent;
using Akov.DataGenerator.Core;
using Akov.DataGenerator.Schema;

namespace Akov.DataGenerator.FluentSyntax;

/// <summary>
/// Manages type-based configurations and property metadata for data generation.
/// A scheme can be built with the fluent API, loaded from JSON, or both.
/// </summary>
public class DataScheme
{
    private readonly ConcurrentDictionary<Type, TypeBuilderBase> _typeObjects = new();
    private readonly Dictionary<string, TypeDefinition> _definitions = new(StringComparer.Ordinal);
    private readonly object _bindLock = new();
    private SchemeJsonOptions _jsonOptions = new();
    private int _version;

    internal int Version => _version;

    /// <summary>
    /// The names of the types defined by the JSON part of the scheme.
    /// </summary>
    public IReadOnlyCollection<string> DefinedTypeNames => _definitions.Keys;

    /// <summary>
    /// Retrieves or creates a <see cref="TypeBuilder{T}"/> instance for the specified type.
    /// </summary>
    /// <typeparam name="T">The type for which to retrieve or create a type builder.</typeparam>
    /// <returns>A <see cref="TypeBuilder{T}"/> instance used for configuring type-based rules.</returns>
    public TypeBuilder<T> ForType<T>()
    {
        lock (_bindLock)
        {
            var existing = GetOrBind(typeof(T));
            if (existing is TypeBuilder<T> typed) return typed;

            var builder = existing is null ? new TypeBuilder<T>() : new TypeBuilder<T>(existing);
            _typeObjects[typeof(T)] = builder;
            Interlocked.Increment(ref _version);
            return builder;
        }
    }

    /// <summary>
    /// Loads a scheme from JSON. Types are matched to CLR types by name (or full name) when they are first used;
    /// types without a CLR counterpart can be generated with <see cref="SimpleDataGenerator.GenerateRecord(string)"/>.
    /// </summary>
    /// <exception cref="FormatException">The JSON does not follow the scheme format.</exception>
    public static DataScheme FromJson(string json, SchemeJsonOptions? options = null)
    {
        var scheme = new DataScheme { _jsonOptions = options ?? new SchemeJsonOptions() };
        foreach (var definition in SchemeJson.Parse(json))
            scheme._definitions[definition.Key] = definition.Value;
        return scheme;
    }

    /// <summary>
    /// Loads a scheme from a JSON file.
    /// </summary>
    public static DataScheme FromJsonFile(string path, SchemeJsonOptions? options = null)
        => FromJson(File.ReadAllText(path), options);

    /// <summary>
    /// Exports the scheme as JSON: every configured type, the types they refer to, and the declarative rules.
    /// The result can be loaded with <see cref="FromJson"/> or used by the <c>datagen</c> tool.
    /// </summary>
    /// <exception cref="NotSupportedException">
    /// The scheme has rules that exist only as code (calculated properties, decorators, custom rules)
    /// and <see cref="SchemeJsonOptions.SkipCodeRules"/> is not set.
    /// </exception>
    public string ToJson(SchemeJsonOptions? options = null)
        => SchemeExporter.Export(this, options ?? _jsonOptions);

    internal SchemeJsonOptions JsonOptions => _jsonOptions;

    internal IEnumerable<TypeBuilderBase> TypeBuilders => _typeObjects.Values;

    internal IReadOnlyDictionary<string, TypeDefinition> Definitions => _definitions;

    internal Property? LookupFor(Type type, string propertyName)
        => GetOrBind(type)?.TypeProperties.GetValueOrDefault(propertyName);

    /// <summary>
    /// Returns the builder of the type: the fluent one, or one bound from a JSON definition on first use.
    /// </summary>
    internal TypeBuilderBase? GetOrBind(Type type)
    {
        if (_typeObjects.TryGetValue(type, out var builder)) return builder;
        if (_definitions.Count == 0) return null;

        string? name = type.FullName is not null && _definitions.ContainsKey(type.FullName) ? type.FullName
            : _definitions.ContainsKey(type.Name) ? type.Name
            : null;
        if (name is null) return null;

        lock (_bindLock)
        {
            if (_typeObjects.TryGetValue(type, out builder)) return builder;

            builder = new BoundTypeBuilder(type);
            foreach (var definition in _definitions[name].Properties)
            {
                if (!builder.TypeProperties.TryGetValue(definition.Key, out var property))
                    throw new ArgumentException(
                        $"The scheme defines property {name}.{definition.Key}, but type {type.FullName} has no such generatable property. " +
                        $"Its properties: {string.Join(", ", builder.TypeProperties.Keys)}.");

                PropertyDefinitionBinder.Apply(property, definition.Value, _jsonOptions);
            }

            _typeObjects[type] = builder;
            return builder;
        }
    }
}
