using Akov.DataGenerator.FluentSyntax;
using Akov.DataGenerator.Templates;
using Akov.DataGenerator.Utilities;

namespace Akov.DataGenerator.Tests;

public class TemplateTests
{
    private static readonly string WordsFile = Path.Combine(AppContext.BaseDirectory, "TestData", "words.txt");

    private static string Render(string template, int seed = 1, DataGeneratorOptions? options = null)
    {
        var scheme = new DataScheme();
        scheme.ForType<Address>().Property(a => a.Street).Template(template);
        options ??= new DataGeneratorOptions();
        options.Seed = seed;
        return new SimpleDataGenerator(scheme, options).GenerateForType<Address>().Street;
    }

    [Fact]
    public void Number_placeholder_stays_in_inclusive_range()
    {
        var values = Enumerable.Range(0, 300).Select(seed => int.Parse(Render("[number:5-7]", seed))).ToList();

        Assert.All(values, v => Assert.InRange(v, 5, 7));
        Assert.Equal([5, 6, 7], values.Distinct().OrderBy(v => v));
    }

    [Fact]
    public void Number_placeholder_supports_negative_bounds()
    {
        var values = Enumerable.Range(0, 100).Select(seed => int.Parse(Render("[number:-3--1]", seed)));

        Assert.All(values, v => Assert.InRange(v, -3, -1));
    }

    [Fact]
    public void Number_placeholder_with_min_above_max_fails()
        => Assert.Throws<ArgumentException>(() => Render("[number:9-1]"));

    [Fact]
    public void Oneof_placeholder_picks_a_trimmed_option()
    {
        var values = Enumerable.Range(0, 100).Select(seed => Render("[oneof:Europe, America ,Africa]", seed)).Distinct().OrderBy(v => v);

        Assert.Equal(["Africa", "America", "Europe"], values);
    }

    [Fact]
    public void Resource_placeholder_picks_from_embedded_list()
    {
        var names = ResourceValueProvider.Instance.GetValues("Firstnames");

        Assert.NotEmpty(names);
        Assert.Contains(Render("[resource:Firstnames]"), names);
    }

    [Fact]
    public void Every_documented_resource_exists()
    {
        foreach (var name in ResourceValueProvider.ResourceNames)
            Assert.NotEmpty(ResourceValueProvider.Instance.GetValues(name));
    }

    [Fact]
    public void Resource_placeholder_filters_by_length()
    {
        var values = Enumerable.Range(0, 100).Select(seed => Render("[resource:Firstnames:3-4]", seed));

        Assert.All(values, v => Assert.InRange(v.Length, 3, 4));
    }

    [Fact]
    public void Resource_placeholder_with_impossible_length_fails()
        => Assert.Throws<InvalidOperationException>(() => Render("[resource:Firstnames:90-99]"));

    [Fact]
    public void Unknown_resource_fails_with_available_names()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Render("[resource:Planets]"));

        Assert.Contains("Firstnames", error.Message);
    }

    [Fact]
    public void File_placeholder_reads_comma_and_line_separated_values()
    {
        var values = Enumerable.Range(0, 200).Select(seed => Render($"[file:{WordsFile}]", seed)).Distinct().OrderBy(v => v);

        Assert.Equal(["Alpha", "Beta", "Delta", "Epsilon", "Gamma"], values);
    }

    [Fact]
    public void File_placeholder_filters_by_length()
    {
        var values = Enumerable.Range(0, 100).Select(seed => Render($"[file:{WordsFile}:4-4]", seed)).Distinct();

        Assert.Equal(["Beta"], values);
    }

    [Fact]
    public void Missing_file_fails()
        => Assert.Throws<FileNotFoundException>(() => Render("[file:does-not-exist.txt]"));

    [Fact]
    public void File_placeholder_is_plain_text_when_files_are_not_allowed()
    {
        string template = $"[file:{WordsFile}]";

        Assert.Equal(template, Render(template, options: new DataGeneratorOptions { AllowFileTemplates = false }));
    }

    [Fact]
    public void File_cache_can_be_disabled()
    {
        string path = Path.Combine(Path.GetTempPath(), $"datagen-{Guid.NewGuid():N}.txt");
        try
        {
            var scheme = new DataScheme();
            scheme.ForType<Address>().Property(a => a.Street).Template($"[file:{path}]");

            File.WriteAllText(path, "one");
            var cached = new SimpleDataGenerator(scheme, new DataGeneratorOptions { Seed = 1 });
            var uncached = new SimpleDataGenerator(scheme, new DataGeneratorOptions { Seed = 1, FileReadConfig = new FileReadConfig(false) });
            Assert.Equal("one", cached.GenerateForType<Address>().Street);
            Assert.Equal("one", uncached.GenerateForType<Address>().Street);

            File.WriteAllText(path, "two");
            Assert.Equal("one", cached.GenerateForType<Address>().Street);
            Assert.Equal("two", uncached.GenerateForType<Address>().Street);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Text_and_unknown_placeholders_are_kept()
    {
        Assert.Equal("plain text", Render("plain text"));
        Assert.Equal("[unknown:thing] [not a placeholder] [", Render("[unknown:thing] [not a placeholder] ["));
        Assert.Equal("", Render(""));
    }

    [Fact]
    public void Placeholders_are_combined_with_text()
    {
        string value = Render("Note: [number:100-999] [resource:Firstnames] [oneof:Europe,America,Africa].");

        Assert.Matches(@"^Note: \d{3} .+ (Europe|America|Africa)\.$", value);
    }

    [Fact]
    public void Bracket_before_a_placeholder_is_kept()
        => Assert.Matches(@"^\[a \d$", Render("[a [number:1-9]"));

    [Fact]
    public void Custom_pool_provider_is_used()
    {
        var options = new DataGeneratorOptions();
        options.TemplateProviders.Add(new PoolValueProvider().Add("Departments", ["Sales", "R&D"]));

        var values = Enumerable.Range(0, 50).Select(seed => Render("[pool:Departments]", seed, CloneWithPool())).Distinct().OrderBy(v => v);

        Assert.Equal(["R&D", "Sales"], values);
        Assert.Throws<InvalidOperationException>(() => Render("[pool:Missing]", 1, options));

        static DataGeneratorOptions CloneWithPool()
        {
            var o = new DataGeneratorOptions();
            o.TemplateProviders.Add(new PoolValueProvider().Add("Departments", ["Sales", "R&D"]));
            return o;
        }
    }

    [Fact]
    public void Static_template_processor_still_works()
    {
        string first = TemplateProcessor.CreateValue(new Random(5), "[resource:Cities] [number:1-9]");
        string second = TemplateProcessor.CreateValue(new Random(5), "[resource:Cities] [number:1-9]");

        Assert.Equal(first, second);
        Assert.Matches(@" \d$", first);
    }

    [Fact]
    public void Length_rule_is_ignored_for_templates()
    {
        var scheme = new DataScheme();
        scheme.ForType<Address>().Property(a => a.Street).Template("ab").Length(50, 60);

        Assert.Equal("ab", new SimpleDataGenerator(scheme, seed: 1).GenerateForType<Address>().Street);
    }
}
