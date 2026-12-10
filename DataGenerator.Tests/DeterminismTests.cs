using System.Collections.Concurrent;
using Akov.DataGenerator.Core;
using Akov.DataGenerator.FluentSyntax;
using Akov.DataGenerator.Generators;
using Akov.DataGenerator.Randoms;

namespace Akov.DataGenerator.Tests;

public class DeterminismTests
{
    private static DataScheme Scheme()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.LastName).Nullable(0.3)
            .Property(p => p.Nickname).Template("[resource:Nouns]-[number:1-99]-[oneof:a,b,c]")
            .Property(p => p.Age).Range(18, 65).GenerationRule("Negative", 0.2, (_, context) => context.Random.Next(-10, 0))
            .Property(p => p.Tags).Count(0, 4)
            .Property(p => p.Addresses).Count(1, 3);
        return scheme;
    }

    [Fact]
    public void Same_seed_produces_identical_data()
    {
        var first = new SimpleDataGenerator(Scheme(), seed: 42).GenerateForType<Person>(50);
        var second = new SimpleDataGenerator(Scheme(), seed: 42).GenerateForType<Person>(50);

        Assert.Equal(TestHelpers.Json(first), TestHelpers.Json(second));
    }

    [Fact]
    public void Different_seeds_produce_different_data()
    {
        var first = new SimpleDataGenerator(Scheme(), seed: 1).GenerateForType<Person>();
        var second = new SimpleDataGenerator(Scheme(), seed: 2).GenerateForType<Person>();

        Assert.NotEqual(TestHelpers.Json(first), TestHelpers.Json(second));
    }

    [Fact]
    public void Consecutive_objects_differ()
    {
        var generator = new SimpleDataGenerator(Scheme(), seed: 42);

        Assert.NotEqual(TestHelpers.Json(generator.GenerateForType<Person>()), TestHelpers.Json(generator.GenerateForType<Person>()));
    }

    [Fact]
    public void Bulk_generation_equals_repeated_single_calls()
    {
        var bulk = new SimpleDataGenerator(Scheme(), seed: 7).GenerateForType<Person>(5);
        var single = new SimpleDataGenerator(Scheme(), seed: 7);

        foreach (var person in bulk)
            Assert.Equal(TestHelpers.Json(person), TestHelpers.Json(single.GenerateForType<Person>()));
    }

    [Fact]
    public void Random_seed_is_exposed_and_replays_the_run()
    {
        var original = new SimpleDataGenerator(Scheme());
        var replay = new SimpleDataGenerator(Scheme(), original.Seed);

        Assert.Equal(TestHelpers.Json(original.GenerateForType<Person>(10)), TestHelpers.Json(replay.GenerateForType<Person>(10)));
    }

    [Fact]
    public void Unseeded_generators_get_different_seeds()
    {
        var seeds = Enumerable.Range(0, 20).Select(_ => new SimpleDataGenerator().Seed).Distinct().Count();

        Assert.True(seeds > 1);
    }

    [Fact]
    public void Parallel_generation_produces_the_same_set_as_sequential()
    {
        const int count = 400;
        var sequential = new SimpleDataGenerator(Scheme(), seed: 99).GenerateForType<Person>(count).Select(TestHelpers.Json).OrderBy(x => x).ToList();

        var generator = new SimpleDataGenerator(Scheme(), seed: 99);
        var bag = new ConcurrentBag<string>();
        Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ => bag.Add(TestHelpers.Json(generator.GenerateForType<Person>())));

        Assert.Equal(sequential, bag.OrderBy(x => x).ToList());
    }

    [Fact]
    public void Guids_are_seeded_and_version_4()
    {
        var first = new SimpleDataGenerator(null, seed: 3).GenerateForType<Person>();
        var second = new SimpleDataGenerator(null, seed: 3).GenerateForType<Person>();

        Assert.Equal(first.Id, second.Id);
        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.Equal('4', first.Id.ToString()[14]);
        Assert.Contains(first.Id.ToString()[19], "89ab");
    }

    [Fact]
    public void Output_is_pinned_for_a_seed_on_every_target_framework()
    {
        // A golden value: it must not change between runtimes or by accident between library versions.
        var scheme = new DataScheme();
        scheme.ForType<Address>()
            .Property(a => a.City).Template("[resource:Cities]")
            .Property(a => a.Street).Template("[resource:Nouns] [oneof:Street,Road,Lane]")
            .Property(a => a.Number).Range(1, 200);

        var addresses = new SimpleDataGenerator(scheme, seed: 42).GenerateForType<Address>(3);

        Assert.Equal(
            "2 extension Lane, Grand Rapids | 53 unit Lane, Orlando | 167 insurance Street, Riverside",
            string.Join(" | ", addresses.Select(a => $"{a.Number} {a.Street}, {a.City}")));
    }

    [Fact]
    public void Generators_do_not_share_state()
    {
        var custom = new SimpleDataGenerator(null, new DataGeneratorOptions { Seed = 1, GeneratorFactory = new ConstantStringFactory() });
        var plain = new SimpleDataGenerator(null, new DataGeneratorOptions { Seed = 1 });

        for (int i = 0; i < 10; i++)
        {
            Assert.Equal("constant", custom.GenerateForType<Address>().Street);
            Assert.NotEqual("constant", plain.GenerateForType<Address>().Street);
        }
    }

    [Fact]
    public void Custom_random_factory_is_used_per_generator()
    {
        var factory = new CountingRandomFactory();
        var generator = new SimpleDataGenerator(null, new DataGeneratorOptions { Seed = 5, RandomFactory = factory });

        generator.GenerateForType<Address>(3);

        Assert.Equal(3, factory.Seeds.Count);
        Assert.Equal(3, factory.Seeds.Distinct().Count());
    }

    [Fact]
    public void Dates_do_not_depend_on_the_clock_or_time_zone()
    {
        var person = new SimpleDataGenerator(null, seed: 11).GenerateForType<Person>();

        Assert.InRange(person.Created, new DateTime(2020, 1, 1), new DateTime(2026, 1, 1));
        Assert.Equal(TimeSpan.Zero, person.Updated.Offset);
        Assert.InRange(person.Updated, new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Assert.InRange(person.Birth, new DateOnly(2020, 1, 1), new DateOnly(2026, 1, 1));
    }

    private sealed class ConstantStringFactory : GeneratorFactory
    {
        protected override Dictionary<string, GeneratorBase> GetGeneratorsMapping()
        {
            var mapping = base.GetGeneratorsMapping();
            mapping[nameof(String)] = new ConstantGenerator("constant");
            return mapping;
        }
    }

    private sealed class CountingRandomFactory : IRandomFactory
    {
        public List<int> Seeds { get; } = [];

        public Random Create(int seed)
        {
            Seeds.Add(seed);
            return new Random(seed);
        }
    }
}
