using System.Collections.Concurrent;
using System.Reflection;

namespace Akov.DataGenerator.Templates;

/// <summary>
/// Serves the lists embedded in the library: <c>[resource:Firstnames]</c>. Each list holds one value per line,
/// so values may contain commas (for example addresses).
/// </summary>
public sealed class ResourceValueProvider : ITemplateValueProvider
{
    private const string FullResourceNameFormat = "Akov.DataGenerator.Resources.{0}.txt";
    private static readonly ConcurrentDictionary<string, IReadOnlyList<string>> Cache = new(StringComparer.Ordinal);

    /// <summary>
    /// The names of the embedded resources.
    /// </summary>
    public static IReadOnlyList<string> ResourceNames { get; } =
        ["Addresses", "Cities", "Companies", "Countries", "Domains", "Firstnames", "Lastnames", "Nouns", "Streets", "Verbs"];

    public static ResourceValueProvider Instance { get; } = new();

    public string Name => "resource";

    public IReadOnlyList<string> GetValues(string argument)
        => Cache.GetOrAdd(argument, static name =>
        {
            var assembly = typeof(ResourceValueProvider).GetTypeInfo().Assembly;
            using var stream = assembly.GetManifestResourceStream(string.Format(FullResourceNameFormat, name))
                ?? throw new InvalidOperationException(
                    $"Resource '{name}' does not exist. Available resources: {string.Join(", ", ResourceNames)}.");
            using var reader = new StreamReader(stream);
            return SplitLines(reader.ReadToEnd());
        });

    internal static string[] SplitLines(string content)
        => content
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(v => v.Trim())
            .Where(v => v.Length > 0)
            .ToArray();

    internal static string[] SplitValues(string content)
        => content
            .Split([',', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(v => v.Trim())
            .Where(v => v.Length > 0)
            .ToArray();
}

/// <summary>
/// Serves comma or line separated values from a file: <c>[file:lastnames.txt]</c>.
/// </summary>
public sealed class FileValueProvider(Utilities.FileReadConfig? config = null) : ITemplateValueProvider
{
    private readonly bool _useCache = config?.UseCache ?? true;
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _cache = new(StringComparer.Ordinal);

    public string Name => "file";

    public IReadOnlyList<string> GetValues(string argument)
        => _useCache ? _cache.GetOrAdd(argument, Read) : Read(argument);

    private static IReadOnlyList<string> Read(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"File '{path}' not found.", path);

        return ResourceValueProvider.SplitValues(File.ReadAllText(path));
    }
}

/// <summary>
/// Serves in-memory named pools: <c>[pool:Departments]</c>.
/// </summary>
public sealed class PoolValueProvider : ITemplateValueProvider
{
    private readonly Dictionary<string, IReadOnlyList<string>> _pools = new(StringComparer.OrdinalIgnoreCase);

    public string Name => "pool";

    public PoolValueProvider Add(string name, IEnumerable<string> values)
    {
        _pools[name] = values.ToArray();
        return this;
    }

    public IReadOnlyList<string> GetValues(string argument)
        => _pools.TryGetValue(argument, out var values)
            ? values
            : throw new InvalidOperationException(
                $"Pool '{argument}' is not registered. Registered pools: {string.Join(", ", _pools.Keys)}.");
}
