using Akov.DataGenerator.Templates;

// The namespace is kept from v2 for source compatibility.
// ReSharper disable once CheckNamespace
namespace Akov.DataGenerator.Utilities;

/// <summary>
/// Provides functionality to process a template string by replacing specific placeholders
/// with random values, resource values, or file content.
/// </summary>
/// <remarks>
/// Inside rules, calculated properties and custom generators prefer
/// <see cref="Core.GenerationContext.CreateFromTemplate"/>, which uses the generator's seeded random
/// and its registered template providers.
/// </remarks>
public static class TemplateProcessor
{
    private static readonly TemplateEngine Engine = new([ResourceValueProvider.Instance, new FileValueProvider()]);

    /// <summary>
    /// Processes the provided template string by replacing placeholders with random values.
    /// Supports placeholders for number ranges, oneofs, resources, and file content.
    /// </summary>
    /// <param name="random">The random number generator used to generate random values.</param>
    /// <param name="template">The template string containing placeholders to be replaced.</param>
    /// <returns>The processed template with placeholders replaced by generated values.</returns>
    /// <exception cref="FileNotFoundException">Thrown if a file specified in the template is not found.</exception>
    public static string CreateValue(Random random, string template)
        => Engine.Render(random, template);
}

/// <summary>
/// Configures how <c>[file:...]</c> placeholders read files.
/// </summary>
/// <param name="UseCache">When true (the default in v3), a file is read once per generator.</param>
public record FileReadConfig(bool UseCache);
