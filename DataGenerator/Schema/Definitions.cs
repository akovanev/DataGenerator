using Akov.DataGenerator.EdgeCases;
using Akov.DataGenerator.Generators;

namespace Akov.DataGenerator.Schema;

/// <summary>
/// The declarative description of a type in a JSON scheme.
/// </summary>
public sealed class TypeDefinition
{
    /// <summary>
    /// The properties in declaration order.
    /// </summary>
    public Dictionary<string, PropertyDefinition> Properties { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// The declarative description of a property in a JSON scheme. Every member maps to one fluent call.
/// </summary>
public sealed class PropertyDefinition
{
    /// <summary>A scalar type name, a scheme type name, or either followed by <c>[]</c>. Optional when bound to a CLR type.</summary>
    public string? Type { get; set; }
    public bool Ignore { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
    public int? MinCount { get; set; }
    public int? MaxCount { get; set; }
    public DateTime? MinDate { get; set; }
    public DateTime? MaxDate { get; set; }
    public int? MinLength { get; set; }
    public int? MaxLength { get; set; }
    public string? PhoneMask { get; set; }
    public string? Template { get; set; }
    public List<object?>? OneOf { get; set; }
    public string? Generator { get; set; }
    public double? Nullable { get; set; }
    public EdgeCasesDefinition? EdgeCases { get; set; }
    /// <summary>Custom value rules for custom generators (string, number or boolean values).</summary>
    public Dictionary<string, object?>? Rules { get; set; }

    internal bool IsEmpty =>
        !Ignore && Min is null && Max is null && MinCount is null && MaxCount is null && MinDate is null && MaxDate is null &&
        MinLength is null && MaxLength is null && PhoneMask is null && Template is null && OneOf is null && Generator is null &&
        Nullable is null && EdgeCases is null && Rules is null;
}

/// <summary>
/// The edge-case configuration of a property.
/// </summary>
public sealed class EdgeCasesDefinition
{
    /// <summary>The total probability of producing an edge case instead of a regular value.</summary>
    public double Probability { get; set; }

    /// <summary>The pack names. Empty means every built-in pack that applies to the property type.</summary>
    public List<string> Packs { get; } = [];
}

/// <summary>
/// Names the code-based parts a JSON scheme may refer to.
/// </summary>
public sealed class SchemeJsonOptions
{
    /// <summary>
    /// Custom generators by name, in addition to the built-in <c>email</c>, <c>phone</c> and <c>ip</c>.
    /// </summary>
    public Dictionary<string, GeneratorBase> Generators { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Custom edge-case packs, in addition to the built-in ones.
    /// </summary>
    public List<EdgeCasePack> EdgeCasePacks { get; } = [];

    /// <summary>
    /// When exporting: leave out what cannot be expressed in JSON (calculated properties, decorators,
    /// code rules, unnamed custom generators) instead of throwing.
    /// </summary>
    public bool SkipCodeRules { get; set; }
}
