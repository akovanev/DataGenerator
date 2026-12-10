using Akov.DataGenerator.Core;
using Akov.DataGenerator.Core.Constants;
using Akov.DataGenerator.FluentSyntax;
using Akov.DataGenerator.Generators;

namespace Akov.DataGenerator.Tests;

public class RuleTests
{
    private static List<T> Generate<T>(DataScheme scheme, int count = 300, int seed = 1, DataGeneratorOptions? options = null)
    {
        options ??= new DataGeneratorOptions();
        options.Seed = seed;
        return new SimpleDataGenerator(scheme, options).GenerateForType<T>(count);
    }

    [Fact]
    public void Integer_range_is_inclusive_on_both_ends()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.Age).Range(1, 3)
            .Property(p => p.Code).Range(10, 12)
            .Property(p => p.Small).Range(-1, 1)
            .Property(p => p.Tiny).Range(254, 255);

        var people = Generate<Person>(scheme);

        Assert.Equal([1, 2, 3], people.Select(p => p.Age).Distinct().OrderBy(v => v));
        Assert.Equal([10L, 11L, 12L], people.Select(p => p.Code).Distinct().OrderBy(v => v));
        Assert.Equal([(short)-1, (short)0, (short)1], people.Select(p => p.Small).Distinct().OrderBy(v => v));
        Assert.Equal([(byte)254, (byte)255], people.Select(p => p.Tiny).Distinct().OrderBy(v => v));
    }

    [Fact]
    public void Floating_range_stays_within_bounds()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.Score).Range(1.5, 2.5)
            .Property(p => p.Ratio).Range(0, 1)
            .Property(p => p.Balance).Range(-10, 10);

        var people = Generate<Person>(scheme);

        Assert.All(people, p => Assert.InRange(p.Score, 1.5, 2.5));
        Assert.All(people, p => Assert.InRange(p.Ratio, 0f, 1f));
        Assert.All(people, p => Assert.InRange(p.Balance, -10m, 10m));
    }

    [Fact]
    public void Defaults_are_used_without_configuration()
    {
        var people = Generate<Person>(new DataScheme());

        Assert.All(people, p => Assert.InRange(p.Age, 0, 1000));
        Assert.All(people, p => Assert.InRange(p.Nickname.Length, 10, 20));
        Assert.All(people, p => Assert.InRange(p.Tags.Length, 1, 3));
        Assert.All(people, p => Assert.Matches("^[A-Za-z]+$", p.Nickname));
        Assert.All(people, p => Assert.True(Enum.IsDefined(p.Level)));
        Assert.Equal(3, people.Select(p => p.Level).Distinct().Count());
        Assert.Contains(people, p => p.Active);
        Assert.Contains(people, p => !p.Active);
        Assert.All(people, p => Assert.InRange(p.Duration, TimeSpan.Zero, TimeSpan.FromDays(1)));
    }

    [Fact]
    public void Date_range_is_respected()
    {
        var min = new DateTime(2001, 2, 3);
        var max = new DateTime(2001, 2, 10);
        var scheme = new DataScheme();
        scheme.ForType<Person>().Property(p => p.Created).Range(min, max).Property(p => p.Birth).Range(min, max);

        var people = Generate<Person>(scheme);

        Assert.All(people, p => Assert.InRange(p.Created, min, max));
        Assert.All(people, p => Assert.InRange(p.Birth, DateOnly.FromDateTime(min), DateOnly.FromDateTime(max)));
    }

    [Fact]
    public void Length_sets_string_length()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>().Property(p => p.Nickname).Length(2, 4);

        var lengths = Generate<Person>(scheme).Select(p => p.Nickname.Length).Distinct().OrderBy(v => v);

        Assert.Equal([2, 3, 4], lengths);
    }

    [Fact]
    public void Count_sets_collection_size_and_range_applies_to_elements()
    {
        var scheme = new DataScheme();
        scheme.ForType<Collections>()
            .Property(c => c.Array).Count(2, 4).Range(7, 9)
            .Property(c => c.List).Count(0, 1).Template("[oneof:x,y]")
            .Property(c => c.Objects).Count(2);

        var items = Generate<Collections>(scheme);

        Assert.Equal([2, 3, 4], items.Select(c => c.Array.Length).Distinct().OrderBy(v => v));
        Assert.All(items.SelectMany(c => c.Array), v => Assert.InRange(v, 7, 9));
        Assert.Equal([0, 1], items.Select(c => c.List.Count).Distinct().OrderBy(v => v));
        Assert.All(items.SelectMany(c => c.List), v => Assert.Contains(v, new[] { "x", "y" }));
        Assert.Equal([0, 1, 2], items.Select(c => c.Objects.Count).Distinct().OrderBy(v => v));
    }

    [Fact]
    public void Invalid_count_is_rejected()
    {
        var builder = new DataScheme().ForType<Collections>().Property(c => c.Array);

        Assert.Throws<ArgumentException>(() => builder.Count(3, 1));
        Assert.Throws<ArgumentException>(() => builder.Count(-1, 1));
    }

    [Fact]
    public void Nullable_produces_nulls_at_the_requested_rate()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.LastName).Nullable(0.25)
            .Property(p => p.Optional).Nullable(0.5)
            .Property(p => p.Main).Nullable(1);

        var people = Generate<Person>(scheme, 2000);

        Assert.InRange(people.Count(p => p.LastName is null) / 2000.0, 0.21, 0.29);
        Assert.InRange(people.Count(p => p.Optional is null) / 2000.0, 0.46, 0.54);
        Assert.All(people, p => Assert.Null(p.Main));
    }

    [Fact]
    public void Without_nullable_rule_values_are_never_null()
    {
        var people = Generate<Person>(new DataScheme());

        Assert.All(people, p => Assert.NotNull(p.LastName));
        Assert.All(people, p => Assert.NotNull(p.Optional));
        Assert.All(people, p => Assert.NotNull(p.Main));
    }

    [Fact]
    public void Nullable_on_a_non_nullable_property_fails_when_configured()
    {
        var builder = new DataScheme().ForType<Person>();

        var error = Assert.Throws<InvalidOperationException>(() => builder.Property(p => p.FirstName).Nullable(0.1));
        Assert.Contains("FirstName", error.Message);
        Assert.Throws<InvalidOperationException>(() => builder.Property(p => p.Age).Nullable(0.1));
    }

    [Fact]
    public void Generation_rule_fires_at_its_probability()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>().Property(p => p.Age).Range(1, 5)
            .GenerationRule("Negative", 0.1, (_, context) => context.Random.Next(-5, 0))
            .GenerationRule("Huge", 0.2, _ => 1_000_000);

        var ages = Generate<Person>(scheme, 2000).Select(p => p.Age).ToList();

        Assert.InRange(ages.Count(a => a < 0) / 2000.0, 0.07, 0.13);
        Assert.InRange(ages.Count(a => a == 1_000_000) / 2000.0, 0.17, 0.23);
        Assert.All(ages.Where(a => a is >= 0 and < 1_000_000), a => Assert.InRange(a, 1, 5));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    public void Invalid_probability_is_rejected(double probability)
    {
        var builder = new DataScheme().ForType<Person>().Property(p => p.Age);

        Assert.Throws<ArgumentException>(() => builder.GenerationRule("Bad", probability, _ => 0));
    }

    [Fact]
    public void Probabilities_above_one_in_total_are_rejected()
    {
        var builder = new DataScheme().ForType<Person>().Property(p => p.Optional).Nullable(0.6);

        Assert.Throws<ArgumentException>(() => builder.GenerationRule("TooMuch", 0.5, _ => 0));
    }

    [Fact]
    public void Probability_one_always_fires_and_zero_never()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.Age).GenerationRule("Always", 1, _ => -1)
            .Property(p => p.Code).Range(1, 5).GenerationRule("Never", 0, _ => -1L);

        var people = Generate<Person>(scheme);

        Assert.All(people, p => Assert.Equal(-1, p.Age));
        Assert.All(people, p => Assert.InRange(p.Code, 1, 5));
    }

    [Fact]
    public void Rule_values_are_converted_to_the_property_type()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.Code).GenerationRule("IntForLong", 1, _ => 7)
            .Property(p => p.Level).FromCollection(["High"])
            .Property(p => p.Balance).FromCollection([1.5]);

        var person = Generate<Person>(scheme, 1)[0];

        Assert.Equal(7L, person.Code);
        Assert.Equal(Level.High, person.Level);
        Assert.Equal(1.5m, person.Balance);
    }

    [Fact]
    public void From_collection_picks_only_listed_values()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>().Property(p => p.Nickname).FromCollection(["Bachelor", "Master", "Doctor"]);

        var values = Generate<Person>(scheme).Select(p => p.Nickname).Distinct().OrderBy(v => v);

        Assert.Equal(["Bachelor", "Doctor", "Master"], values);
        Assert.Throws<ArgumentException>(() => new DataScheme().ForType<Person>().Property(p => p.Nickname).FromCollection([]));
    }

    [Fact]
    public void From_collection_works_on_object_typed_properties()
    {
        var scheme = new DataScheme();
        scheme.ForType<Measurement>().Property(m => m.Anything).FromCollection([1, "two"]);

        var values = Generate<Measurement>(scheme).Select(m => m.Anything).Distinct().ToList();

        Assert.Equal(2, values.Count);
        Assert.Contains(1, values);
        Assert.Contains("two", values);
    }

    [Fact]
    public void Ignore_keeps_the_initial_value()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>().Ignore(p => p.Untouched).Property(p => p.Tags).Ignore(p => p.Addresses);

        var person = Generate<Person>(scheme, 1)[0];

        Assert.Equal("initial", person.Untouched);
        Assert.Empty(person.Addresses);
        Assert.NotEmpty(person.Tags);
    }

    [Fact]
    public void Decorate_transforms_the_value_including_nulls()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.Nickname).Template("abc").Decorate(v => v?.ToString()?.ToUpperInvariant())
            .Property(p => p.LastName).Nullable(1).Decorate(v => v ?? "was null");

        var person = Generate<Person>(scheme, 1)[0];

        Assert.Equal("ABC", person.Nickname);
        Assert.Equal("was null", person.LastName);
    }

    [Fact]
    public void Construct_sees_generated_values_and_the_context()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.FirstName).Template("[resource:Firstnames]")
            .Property(p => p.Email).Construct(p => $"{p.FirstName}@example.com")
            .Property(p => p.Nickname).Construct((p, context) => $"{p.FirstName}-{context.CreateFromTemplate("[number:1-9]")}-{context.Random.Next(1, 10)}")
                .Decorate(v => v?.ToString()?.ToLowerInvariant());

        var first = Generate<Person>(scheme, 20);
        var second = Generate<Person>(scheme, 20);

        Assert.All(first, p => Assert.Equal($"{p.FirstName}@example.com", p.Email));
        Assert.All(first, p => Assert.Matches($"^{p.FirstName.ToLowerInvariant()}-\\d-\\d$", p.Nickname));
        Assert.Equal(first.Select(p => p.Nickname), second.Select(p => p.Nickname));
    }

    [Fact]
    public void Custom_generator_receives_value_rules_and_settings()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.Nickname).UseGenerator(new RepeatGenerator(), settings: 3).ValueRule("Letter", "z")
            .Property(p => p.Tags).Count(2).UseGenerator(new ConstantGenerator("tag"));

        var person = Generate<Person>(scheme, 1)[0];

        Assert.Equal("zzz", person.Nickname);
        Assert.All(person.Tags, t => Assert.Equal("tag", t));
    }

    [Fact]
    public void Phone_mask_and_built_in_generators()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.Nickname).UseGenerator(new PhoneGenerator()).PhoneMask("(##) ##-##")
            .Property(p => p.FirstName).UseGenerator(new IpGenerator())
            .Property(p => p.LastName).UseGenerator(new EmailGenerator())
            .Property(p => p.Untouched).UseGenerator(new PhoneGenerator());

        var people = Generate<Person>(scheme, 50);

        Assert.All(people, p => Assert.Matches(@"^\(\d\d\) \d\d-\d\d$", p.Nickname));
        Assert.All(people, p => Assert.Matches(@"^\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}$", p.FirstName));
        Assert.All(people, p => Assert.Matches(@"^[a-z']+[.-][a-z']+@[a-z0-9.-]+$", p.LastName!));
        Assert.All(people, p => Assert.Matches(@"^\+45 \d\d \d\d \d\d \d\d$", p.Untouched));
    }

    [Fact]
    public void Property_names_are_inferred_unless_disabled_or_configured()
    {
        var inferred = Generate<Person>(new DataScheme(), 20);
        var plain = Generate<Person>(new DataScheme(), 20, options: new DataGeneratorOptions { InferFromPropertyNames = false });

        var scheme = new DataScheme();
        scheme.ForType<Person>().Property(p => p.Email).Template("fixed");
        var configured = Generate<Person>(scheme, 5);

        var firstNames = Akov.DataGenerator.Templates.ResourceValueProvider.Instance.GetValues("Firstnames");
        Assert.All(inferred, p => Assert.Contains("@", p.Email));
        Assert.All(inferred, p => Assert.Contains(p.FirstName, firstNames));
        Assert.All(inferred, p => Assert.NotEmpty(p.Main!.City));
        Assert.All(plain, p => Assert.Matches("^[A-Za-z]{10,20}$", p.Email));
        Assert.All(configured, p => Assert.Equal("fixed", p.Email));
    }

    [Fact]
    public void Scheme_changes_after_first_use_are_picked_up()
    {
        var scheme = new DataScheme();
        var generator = new SimpleDataGenerator(scheme, seed: 1);
        Assert.NotEqual("late", generator.GenerateForType<Address>().Street);

        scheme.ForType<Address>().Property(a => a.Street).Template("late");

        Assert.Equal("late", generator.GenerateForType<Address>().Street);
    }

    [Fact]
    public void Default_values_can_be_read_and_explicit_rules_are_tracked()
    {
        var property = Property.CreateProperty(typeof(Person).GetProperty(nameof(Person.Age))!);

        Assert.Equal(0, property.GetValueRule(ValueRules.MinValue));
        Assert.False(property.HasExplicitRule(ValueRules.MinValue));
        property.SetValueRule(ValueRules.MinValue, 5);
        Assert.True(property.HasExplicitRule(ValueRules.MinValue));
        Assert.Null(property.GetValueRule("Missing"));
    }

    [Fact]
    public void Selecting_something_else_than_a_property_fails()
    {
        var builder = new DataScheme().ForType<Person>();

        Assert.Throws<ArgumentException>(() => builder.Property(p => p.FirstName.Length + 1));
        Assert.Throws<ArgumentException>(() => builder.Property(p => p.ReadOnly));
    }

    private sealed class RepeatGenerator : GeneratorBase<string>
    {
        public override string CreateRandomValue(Property property, GenerationContext context)
            => new(property.GetValueRule("Letter")!.ToString()![0], (int)property.GetValueRule(nameof(RepeatGenerator))!);
    }
}
