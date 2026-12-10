using Akov.DataGenerator.Templates;

namespace Akov.DataGenerator.Core;

/// <summary>
/// The state of one top-level generation call: the seeded random, the template providers and the current path.
/// Generators, rules and calculated properties should take all randomness from <see cref="Random"/>.
/// </summary>
public sealed class GenerationContext
{
    private readonly TemplateEngine _templates;
    private readonly List<(string? Name, int Index)> _path = [];
    private readonly Dictionary<string, int> _typeDepth = new(StringComparer.Ordinal);
    private readonly List<FiredRule>? _firedRules;

    internal GenerationContext(Random random, int seed, TemplateEngine templates, bool collectReport)
    {
        Random = random;
        Seed = seed;
        _templates = templates;
        _firedRules = collectReport ? [] : null;
    }

    /// <summary>
    /// The random instance of this generation call.
    /// </summary>
    public Random Random { get; }

    /// <summary>
    /// The seed this generation call was started with. It is derived from the generator seed and the call index.
    /// </summary>
    public int Seed { get; }

    /// <summary>
    /// The path of the value being generated, for example <c>StudentGroup.Students[2].Year</c>.
    /// </summary>
    public string Path
    {
        get
        {
            var builder = new System.Text.StringBuilder();
            foreach (var (name, index) in _path)
            {
                if (name is null) builder.Append('[').Append(index).Append(']');
                else builder.Append(builder.Length > 0 ? "." : "").Append(name);
            }
            return builder.ToString();
        }
    }

    /// <summary>
    /// Renders a template such as <c>"@[resource:Domains]"</c> with the seeded random and the registered providers.
    /// </summary>
    public string CreateFromTemplate(string template) => _templates.Render(Random, template);

    internal IReadOnlyList<FiredRule> FiredRules => (IReadOnlyList<FiredRule>?)_firedRules ?? [];

    internal void Push(string? name, int index) => _path.Add((name, index));

    internal void Pop() => _path.RemoveAt(_path.Count - 1);

    internal void ReportRule(string ruleName, object? value)
        => _firedRules?.Add(new FiredRule(Path, ruleName, value));

    internal int GetDepth(string typeKey)
        => _typeDepth.TryGetValue(typeKey, out int depth) ? depth : 0;

    internal void Enter(string typeKey) => _typeDepth[typeKey] = GetDepth(typeKey) + 1;

    internal void Leave(string typeKey) => _typeDepth[typeKey] = GetDepth(typeKey) - 1;
}

/// <summary>
/// A generation rule that replaced the default value of a property.
/// </summary>
/// <param name="Path">Where the value sits, for example <c>StudentGroup.Students[2].Year</c>.</param>
/// <param name="RuleName">The rule name, for example <c>Nulls</c>, <c>EdgeCase.Boundaries</c> or a custom name.</param>
/// <param name="Value">The value the rule produced.</param>
public sealed record FiredRule(string Path, string RuleName, object? Value);

/// <summary>
/// A generated value together with the rules that fired while generating it.
/// </summary>
/// <param name="Value">The generated value.</param>
/// <param name="Seed">The seed of this call. Reproduce it with <c>new SimpleDataGenerator(scheme, seed)</c> only for the first call; use <see cref="SimpleDataGenerator.Seed"/> for the whole run.</param>
/// <param name="FiredRules">The rules that replaced default values, in generation order.</param>
public sealed record GenerationResult<T>(T Value, int Seed, IReadOnlyList<FiredRule> FiredRules);
