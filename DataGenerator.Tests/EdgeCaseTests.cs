using Akov.DataGenerator.EdgeCases;
using Akov.DataGenerator.FluentSyntax;

namespace Akov.DataGenerator.Tests;

public class EdgeCaseTests
{
    [Fact]
    public void Every_pack_has_values_for_strings_and_none_contains_duplicates()
    {
        foreach (var pack in EdgeCasePack.All)
        {
            var values = pack.GetValues(typeof(string));
            Assert.NotEmpty(values);
            Assert.Equal(values.Count, values.Distinct().Count());
        }
    }

    [Theory]
    [InlineData(typeof(int))]
    [InlineData(typeof(long))]
    [InlineData(typeof(short))]
    [InlineData(typeof(byte))]
    [InlineData(typeof(double))]
    [InlineData(typeof(float))]
    [InlineData(typeof(decimal))]
    [InlineData(typeof(Guid))]
    [InlineData(typeof(DateTime))]
    [InlineData(typeof(DateTimeOffset))]
    [InlineData(typeof(DateOnly))]
    [InlineData(typeof(TimeSpan))]
    [InlineData(typeof(int?))]
    public void Boundaries_have_values_of_the_exact_type(Type type)
    {
        var values = EdgeCasePack.Boundaries.GetValues(type);
        var expected = Nullable.GetUnderlyingType(type) ?? type;

        Assert.NotEmpty(values);
        Assert.All(values, v => Assert.IsType(expected, v));
    }

    [Fact]
    public void String_packs_do_not_apply_to_numbers_and_boundaries_not_to_bool()
    {
        Assert.Empty(EdgeCasePack.Unicode.GetValues(typeof(int)));
        Assert.Empty(EdgeCasePack.Injection.GetValues(typeof(DateTime)));
        Assert.Empty(EdgeCasePack.Boundaries.GetValues(typeof(bool)));
    }

    [Fact]
    public void Find_is_case_insensitive()
    {
        Assert.Same(EdgeCasePack.MalformedDates, EdgeCasePack.Find("malformeddates"));
        Assert.Null(EdgeCasePack.Find("Nope"));
    }

    [Fact]
    public void Edge_cases_fire_at_the_total_probability_split_between_packs()
    {
        var scheme = new DataScheme();
        scheme.ForType<Measurement>().Property(m => m.Text).Template("ok").EdgeCases(0.4, EdgeCasePack.Unicode, EdgeCasePack.Injection);
        var generator = new SimpleDataGenerator(scheme, seed: 3);

        var rules = new List<string>();
        var values = new List<string>();
        for (int i = 0; i < 2000; i++)
        {
            var result = generator.GenerateWithReport<Measurement>();
            values.Add(result.Value.Text);
            rules.AddRange(result.FiredRules.Select(r => r.RuleName));
        }

        var unicode = EdgeCasePack.Unicode.GetValues(typeof(string));
        var injection = EdgeCasePack.Injection.GetValues(typeof(string));
        Assert.InRange(values.Count(v => v != "ok") / 2000.0, 0.36, 0.44);
        Assert.All(values.Where(v => v != "ok"), v => Assert.True(unicode.Contains(v) || injection.Contains(v)));
        Assert.InRange(rules.Count(r => r == "EdgeCase.Unicode") / 2000.0, 0.17, 0.23);
        Assert.InRange(rules.Count(r => r == "EdgeCase.Injection") / 2000.0, 0.17, 0.23);
    }

    [Fact]
    public void Without_packs_every_applicable_pack_is_used()
    {
        var scheme = new DataScheme();
        scheme.ForType<Measurement>()
            .Property(m => m.Text).EdgeCases(1)
            .Property(m => m.Value).EdgeCases(1);
        var generator = new SimpleDataGenerator(scheme, seed: 3);

        var rules = Enumerable.Range(0, 400).SelectMany(_ => generator.GenerateWithReport<Measurement>().FiredRules).ToList();

        Assert.Equal(
            EdgeCasePack.All.Select(p => "EdgeCase." + p.Name).OrderBy(n => n),
            rules.Where(r => r.Path.EndsWith(".Text")).Select(r => r.RuleName).Distinct().OrderBy(n => n));
        Assert.Equal(["EdgeCase.Boundaries"], rules.Where(r => r.Path.EndsWith(".Value")).Select(r => r.RuleName).Distinct());
    }

    [Fact]
    public void Pack_that_does_not_apply_is_rejected_when_configured()
    {
        var builder = new DataScheme().ForType<Measurement>();

        var error = Assert.Throws<ArgumentException>(() => builder.Property(m => m.Value).EdgeCases(0.1, EdgeCasePack.Unicode));
        Assert.Contains("Unicode", error.Message);
        Assert.Throws<ArgumentException>(() => new DataScheme().ForType<Person>().Property(p => p.Active).EdgeCases(0.1));
    }

    [Fact]
    public void Edge_cases_combine_with_nullable_within_probability_one()
    {
        var builder = new DataScheme().ForType<Measurement>().Property(m => m.Note).Nullable(0.5).EdgeCases(0.5);

        Assert.Throws<ArgumentException>(() => builder.GenerationRule("Extra", 0.1, _ => "x"));
    }

    [Fact]
    public void Reconfiguring_edge_cases_replaces_the_previous_ones()
    {
        var scheme = new DataScheme();
        scheme.ForType<Measurement>().Property(m => m.Text).EdgeCases(0.9).EdgeCases(1, EdgeCasePack.Whitespace);

        var texts = new SimpleDataGenerator(scheme, seed: 1).GenerateForType<Measurement>(50).Select(m => m.Text);

        Assert.All(texts, t => Assert.Contains(t, EdgeCasePack.Whitespace.GetValues(typeof(string))));
    }

    [Fact]
    public void On_collections_edge_cases_replace_elements()
    {
        var scheme = new DataScheme();
        scheme.ForType<Measurement>().Property(m => m.Labels).Count(3, 3).Template("ok").EdgeCases(0.5, EdgeCasePack.MalformedDates);
        var generator = new SimpleDataGenerator(scheme, seed: 5);

        var result = generator.GenerateWithReport<Measurement>();
        var all = Enumerable.Range(0, 200).SelectMany(_ => generator.GenerateForType<Measurement>().Labels).ToList();

        Assert.Equal(3, result.Value.Labels.Count);
        Assert.All(result.FiredRules, r => Assert.Matches(@"^Measurement\.Labels\[\d\]$", r.Path));
        Assert.Contains("ok", all);
        Assert.Contains(all, v => v != "ok");
    }

    [Fact]
    public void Custom_pack_can_be_used()
    {
        var pack = new EdgeCasePack("Money", type => type == typeof(int) ? [-1, 999_999_999] : []);
        var scheme = new DataScheme();
        scheme.ForType<Measurement>().Property(m => m.Value).EdgeCases(1, pack);

        var result = new SimpleDataGenerator(scheme, seed: 1).GenerateWithReport<Measurement>();

        Assert.Contains(result.Value.Value, new[] { -1, 999_999_999 });
        Assert.Equal("EdgeCase.Money", Assert.Single(result.FiredRules).RuleName);
    }

    [Fact]
    public void Report_lists_path_rule_and_value()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.LastName).Nullable(1)
            .Property(p => p.Age).GenerationRule("Negative", 1, _ => -7)
            .Property(p => p.Addresses).Count(2, 2);
        scheme.ForType<Address>().Property(a => a.Number).GenerationRule("Zero", 1, _ => 0);

        var result = new SimpleDataGenerator(scheme, seed: 8).GenerateWithReport<Person>();

        Assert.Contains(result.FiredRules, r => r is { Path: "Person.LastName", RuleName: "Nulls", Value: null });
        Assert.Contains(result.FiredRules, r => r is { Path: "Person.Age", RuleName: "Negative", Value: -7 });
        Assert.Contains(result.FiredRules, r => r is { Path: "Person.Addresses[1].Number", RuleName: "Zero" });
        Assert.Contains(result.FiredRules, r => r is { Path: "Person.Main.Number", RuleName: "Zero" });
        Assert.Equal(-7, result.Value.Age);
    }

    [Fact]
    public void Report_is_empty_when_no_rule_fires_and_does_not_change_the_data()
    {
        var plain = new SimpleDataGenerator(null, seed: 4).GenerateForType<Person>();
        var reported = new SimpleDataGenerator(null, seed: 4).GenerateWithReport<Person>();

        Assert.Empty(reported.FiredRules);
        Assert.Equal(TestHelpers.Json(plain), TestHelpers.Json(reported.Value));
    }
}
