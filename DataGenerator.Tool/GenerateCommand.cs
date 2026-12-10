using Akov.DataGenerator.Core;
using Akov.DataGenerator.FluentSyntax;

namespace Akov.DataGenerator.Tool;

public sealed record GenerateRequest(
    string SchemeJson,
    string? TypeName,
    int Count = 10,
    int? Seed = null,
    string Format = "json",
    bool AllowFiles = false,
    bool Report = false);

public sealed record GenerateResult(string Output, int Seed, string TypeName, IReadOnlyList<FiredRule> FiredRules);

/// <summary>
/// The generation behind both the command line and the MCP server.
/// </summary>
public static class GenerateCommand
{
    public const int MaxCount = 1_000_000;

    public static GenerateResult Run(GenerateRequest request)
    {
        if (request.Count < 0 || request.Count > MaxCount)
            throw new ArgumentException($"Count must be between 0 and {MaxCount}.");
        if (Array.IndexOf(RecordWriter.Formats, request.Format.ToLowerInvariant()) < 0)
            throw new ArgumentException($"Unknown format '{request.Format}'. Supported formats: {string.Join(", ", RecordWriter.Formats)}.");

        var scheme = DataScheme.FromJson(request.SchemeJson);
        string typeName = ResolveType(scheme, request.TypeName);

        var generator = new SimpleDataGenerator(scheme, new DataGeneratorOptions
        {
            Seed = request.Seed,
            AllowFileTemplates = request.AllowFiles
        });

        var records = new List<Dictionary<string, object?>>(request.Count);
        var firedRules = new List<FiredRule>();

        for (int i = 0; i < request.Count; i++)
        {
            if (request.Report)
            {
                var result = generator.GenerateRecordWithReport(typeName);
                records.Add(result.Value);
                // Paths are prefixed with the record index: "[3]Student.Year".
                firedRules.AddRange(result.FiredRules.Select(r => r with { Path = $"[{i}]{r.Path}" }));
            }
            else
            {
                records.Add(generator.GenerateRecord(typeName));
            }
        }

        return new GenerateResult(RecordWriter.Write(request.Format, typeName, records), generator.Seed, typeName, firedRules);
    }

    /// <summary>
    /// Checks the scheme by generating one record of every type. Returns the type names.
    /// </summary>
    public static IReadOnlyCollection<string> Validate(string schemeJson, bool allowFiles = false)
    {
        var scheme = DataScheme.FromJson(schemeJson);
        var generator = new SimpleDataGenerator(scheme, new DataGeneratorOptions { Seed = 1, AllowFileTemplates = allowFiles });
        foreach (var typeName in scheme.DefinedTypeNames)
            generator.GenerateRecord(typeName);
        return scheme.DefinedTypeNames;
    }

    private static string ResolveType(DataScheme scheme, string? typeName)
    {
        if (!string.IsNullOrWhiteSpace(typeName)) return typeName;
        if (scheme.DefinedTypeNames.Count == 1) return scheme.DefinedTypeNames.First();

        throw new ArgumentException(
            $"The scheme defines several types; choose one of: {string.Join(", ", scheme.DefinedTypeNames)}.");
    }
}
