using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace Akov.DataGenerator.Templates;

/// <summary>
/// Parses a template once into segments and renders it many times.
/// </summary>
internal sealed class TemplateEngine
{
    private const int MaxCachedTemplates = 2048;
    private static readonly Regex RangePattern = new(@"^(-?\d+)-(-?\d+)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex LengthSuffixPattern = new(@":(\d+)-(\d+)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly Dictionary<string, ITemplateValueProvider> _providers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Segment[]> _compiled = new(StringComparer.Ordinal);

    public TemplateEngine(IEnumerable<ITemplateValueProvider> providers)
    {
        foreach (var provider in providers)
            _providers[provider.Name] = provider;
    }

    public string Render(Random random, string template)
    {
        if (!_compiled.TryGetValue(template, out var segments))
        {
            segments = Parse(template);
            if (_compiled.Count < MaxCachedTemplates)
                _compiled.TryAdd(template, segments);
        }

        if (segments.Length == 1) return segments[0].Render(random);

        var builder = new StringBuilder();
        foreach (var segment in segments)
            builder.Append(segment.Render(random));
        return builder.ToString();
    }

    private Segment[] Parse(string template)
    {
        var segments = new List<Segment>();
        var literal = new StringBuilder();
        int position = 0;

        while (position < template.Length)
        {
            int open = template.IndexOf('[', position);
            if (open < 0) break;

            int close = template.IndexOf(']', open + 1);
            if (close < 0) break;

            // A nested '[' restarts the placeholder: "[a [number:1-2]" keeps "[a " as text.
            int nested = template.LastIndexOf('[', close - 1, close - open - 1);
            if (nested > open) open = nested;

            var segment = TryCreateSegment(template.Substring(open + 1, close - open - 1));
            if (segment is null)
            {
                literal.Append(template, position, close + 1 - position);
            }
            else
            {
                literal.Append(template, position, open - position);
                if (literal.Length > 0)
                {
                    segments.Add(new LiteralSegment(literal.ToString()));
                    literal.Clear();
                }
                segments.Add(segment);
            }

            position = close + 1;
        }

        literal.Append(template, position, template.Length - position);
        if (literal.Length > 0 || segments.Count == 0)
            segments.Add(new LiteralSegment(literal.ToString()));

        return segments.ToArray();
    }

    private Segment? TryCreateSegment(string content)
    {
        int colon = content.IndexOf(':');
        if (colon <= 0 || colon == content.Length - 1) return null;

        string name = content.Substring(0, colon);
        string argument = content.Substring(colon + 1);

        switch (name)
        {
            case "number":
                var range = RangePattern.Match(argument);
                if (!range.Success) return null;
                int min = int.Parse(range.Groups[1].Value);
                int max = int.Parse(range.Groups[2].Value);
                if (min > max)
                    throw new ArgumentException($"Template placeholder [{content}] has min greater than max.");
                return new NumberSegment(min, max);

            case "oneof":
                return new OneOfSegment(argument.Split(',').Select(s => s.Trim()).ToArray());
        }

        if (!_providers.TryGetValue(name, out var provider)) return null;

        int? minLength = null, maxLength = null;
        var suffix = LengthSuffixPattern.Match(argument);
        if (suffix.Success)
        {
            minLength = int.Parse(suffix.Groups[1].Value);
            maxLength = int.Parse(suffix.Groups[2].Value);
            argument = argument.Substring(0, suffix.Index);
        }

        return new ProviderSegment(provider, argument, minLength, maxLength);
    }

    private abstract class Segment
    {
        public abstract string Render(Random random);
    }

    private sealed class LiteralSegment(string text) : Segment
    {
        public override string Render(Random random) => text;
    }

    private sealed class NumberSegment(int min, int max) : Segment
    {
        public override string Render(Random random)
            => (max == int.MaxValue ? random.Next(min, max) : random.Next(min, max + 1)).ToString();
    }

    private sealed class OneOfSegment(string[] options) : Segment
    {
        public override string Render(Random random) => options[random.Next(options.Length)];
    }

    private sealed class ProviderSegment(ITemplateValueProvider provider, string argument, int? minLength, int? maxLength) : Segment
    {
        private Filtered? _filtered;

        public override string Render(Random random)
        {
            var source = provider.GetValues(argument);
            IReadOnlyList<string> values = source;

            if (minLength is not null)
            {
                var filtered = _filtered;
                if (filtered is null || !ReferenceEquals(filtered.Source, source))
                {
                    filtered = new Filtered(source, source.Where(v => v.Length >= minLength && v.Length <= maxLength).ToArray());
                    _filtered = filtered;
                }
                values = filtered.Values;
            }

            return values.Count > 0
                ? values[random.Next(values.Count)]
                : throw new InvalidOperationException(
                    $"No suitable value found for template placeholder [{provider.Name}:{argument}] within the specified range.");
        }

        private sealed class Filtered(IReadOnlyList<string> source, string[] values)
        {
            public IReadOnlyList<string> Source { get; } = source;
            public string[] Values { get; } = values;
        }
    }
}
