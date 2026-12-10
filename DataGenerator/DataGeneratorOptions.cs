using Akov.DataGenerator.Generators;
using Akov.DataGenerator.Randoms;
using Akov.DataGenerator.Templates;
using Akov.DataGenerator.Utilities;

namespace Akov.DataGenerator;

/// <summary>
/// The settings of a <see cref="SimpleDataGenerator"/>. Every generator owns its settings; nothing is shared globally.
/// </summary>
public sealed class DataGeneratorOptions
{
    /// <summary>
    /// The seed. The same seed, scheme and library version produce the same data.
    /// When null, a random seed is chosen and exposed through <see cref="SimpleDataGenerator.Seed"/>.
    /// </summary>
    public int? Seed { get; set; }

    /// <summary>
    /// Creates generators for property types. Defaults to <see cref="Generators.GeneratorFactory"/>.
    /// </summary>
    public IGeneratorFactory? GeneratorFactory { get; set; }

    /// <summary>
    /// Creates the random instance for a seed. Defaults to <c>new Random(seed)</c>.
    /// </summary>
    public IRandomFactory? RandomFactory { get; set; }

    /// <summary>
    /// How <c>[file:...]</c> placeholders read files.
    /// </summary>
    public FileReadConfig? FileReadConfig { get; set; }

    /// <summary>
    /// Set to false to make <c>[file:...]</c> placeholders plain text, for example when templates come from an untrusted source.
    /// </summary>
    public bool AllowFileTemplates { get; set; } = true;

    /// <summary>
    /// Additional template placeholder providers, for example an LLM-backed pool provider.
    /// A provider with the name of a built-in one replaces it.
    /// </summary>
    public IList<ITemplateValueProvider> TemplateProviders { get; } = new List<ITemplateValueProvider>();

    /// <summary>
    /// When true (default), unconfigured string properties named like Email, Phone, FirstName, City etc. get realistic values.
    /// </summary>
    public bool InferFromPropertyNames { get; set; } = true;

    /// <summary>
    /// How many instances of the same type may be nested inside each other. Deeper references become null or empty collections.
    /// </summary>
    public int MaxRecursionDepth { get; set; } = 2;
}
