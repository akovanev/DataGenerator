using System.Text.RegularExpressions;
using Akov.DataGenerator.FluentSyntax;
using Akov.DataGenerator.Generators;
using Akov.DataGenerator.Templates;

namespace Akov.DataGenerator.Tests;

public class ResourceTests
{
    private static IReadOnlyList<string> Get(string name) => ResourceValueProvider.Instance.GetValues(name);

    public static TheoryData<string> Names()
    {
        var data = new TheoryData<string>();
        foreach (var name in ResourceValueProvider.ResourceNames) data.Add(name);
        return data;
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Resources_are_clean(string name)
    {
        var values = Get(name);

        Assert.True(values.Count >= 100, $"{name} has only {values.Count} values");
        Assert.Equal(values.Count, values.Distinct(StringComparer.Ordinal).Count());
        Assert.All(values, v =>
        {
            Assert.Equal(v.Trim(), v);
            Assert.DoesNotContain("  ", v);
            Assert.DoesNotMatch(@"[{}\[\]\t]", v);
        });
    }

    [Fact]
    public void Only_addresses_contain_commas()
    {
        foreach (var name in ResourceValueProvider.ResourceNames.Where(n => n != "Addresses"))
            Assert.All(Get(name), v => Assert.DoesNotContain(",", v));
    }

    [Fact]
    public void Addresses_are_well_formed_and_consistent_with_the_other_lists()
    {
        var pattern = new Regex(@"^(?<number>\d{1,5}) (?<street>[A-Za-z' ]+?)(, (Apt \d{1,2}[A-D]|Suite \d{3}))?, (?<city>[A-Za-z.' -]+), (?<state>[A-Z]{2}) (?<zip>\d{5})$");
        var streets = Get("Streets").ToHashSet();
        var cities = Get("Cities").ToHashSet();
        var states = new HashSet<string>(
            "AL AK AZ AR CA CO CT DE DC FL GA HI ID IL IN IA KS KY LA ME MD MA MI MN MS MO MT NE NV NH NJ NM NY NC ND OH OK OR PA RI SC SD TN TX UT VT VA WA WV WI WY".Split(' '));

        var addresses = Get("Addresses");
        Assert.Equal(1000, addresses.Count);
        Assert.All(addresses, a =>
        {
            var match = pattern.Match(a);
            Assert.True(match.Success, a);
            Assert.Contains(match.Groups["street"].Value, streets);
            Assert.Contains(match.Groups["city"].Value, cities);
            Assert.Contains(match.Groups["state"].Value, states);
        });

        // A city with a given state always has the same ZIP code.
        var zipByCity = addresses
            .Select(a => pattern.Match(a))
            .GroupBy(m => (m.Groups["city"].Value, m.Groups["state"].Value))
            .Select(g => g.Select(m => m.Groups["zip"].Value).Distinct().Count());
        Assert.All(zipByCity, count => Assert.Equal(1, count));
    }

    [Fact]
    public void Countries_use_current_short_names()
    {
        var countries = Get("Countries");

        Assert.Contains("North Macedonia", countries);
        Assert.Contains("Eswatini", countries);
        Assert.Contains("Burkina Faso", countries);
        Assert.Contains("Democratic Republic of the Congo", countries);
        Assert.DoesNotContain("Swaziland", countries);
        Assert.DoesNotContain("Burkina", countries);
        Assert.InRange(countries.Count, 195, 200);
    }

    [Fact]
    public void Lastnames_are_single_family_names()
    {
        var multiWord = Get("Lastnames").Where(n => n.Contains(' ')).ToList();

        Assert.True(multiWord.Count <= 5, string.Join(", ", multiWord));
    }

    [Fact]
    public void Embedded_resources_and_the_documented_list_match()
    {
        var embedded = typeof(SimpleDataGenerator).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("Akov.DataGenerator.Resources.", StringComparison.Ordinal))
            .Select(n => n["Akov.DataGenerator.Resources.".Length..^".txt".Length])
            .OrderBy(n => n);

        Assert.Equal(ResourceValueProvider.ResourceNames.OrderBy(n => n), embedded);
    }

    [Fact]
    public void Emails_are_plain_lowercase_even_for_names_with_punctuation()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>().Property(p => p.Nickname).UseGenerator(new EmailGenerator());

        var emails = new SimpleDataGenerator(scheme, seed: 1).GenerateForType<Person>(3000).Select(p => p.Nickname).ToList();

        Assert.All(emails, e => Assert.Matches(@"^[a-z]+[.-][a-z]+@[a-z0-9.-]+\.[a-z]{2,}$", e));
        Assert.Contains(emails, e => e.Contains("obrien") || e.Contains("oconnor") || e.Contains("vanderberg") || e.Contains("smithjones"));
    }

    [Fact]
    public void Street_and_address_properties_are_inferred()
    {
        var value = new SimpleDataGenerator(null, seed: 2).GenerateForType<Address>();

        Assert.Contains(value.Street, Get("Streets"));
        Assert.Contains(value.City, Get("Cities"));
    }
}
