using Akov.DataGenerator.FluentSyntax;
using Akov.DataGenerator.Metadata;

namespace Akov.DataGenerator.Tests;

public class TypeTests
{
    [Fact]
    public void All_supported_scalar_types_are_generated()
    {
        var person = new SimpleDataGenerator(null, seed: 1).GenerateForType<Person>();

        Assert.NotEqual(Guid.Empty, person.Id);
        Assert.NotEmpty(person.FirstName);
        Assert.NotEqual(default, person.Created);
        Assert.NotEqual(default, person.Updated);
        Assert.NotEqual(default, person.Birth);
        Assert.NotNull(person.Main);
        Assert.NotEmpty(person.Addresses);
        Assert.All(person.Addresses, a => Assert.NotEmpty(a.Street));
        Assert.Equal("computed", person.ReadOnly);
    }

    [Fact]
    public void Positional_records_are_created_through_their_constructor()
    {
        var scheme = new DataScheme();
        scheme.ForType<PositionalRecord>().Property(r => r.Name).Template("fixed").Property(r => r.Count).Range(5, 5);

        var record = new SimpleDataGenerator(scheme, seed: 1).GenerateForType<PositionalRecord>();

        Assert.Equal("fixed", record.Name);
        Assert.Equal(5, record.Count);
    }

    [Fact]
    public void Calculated_properties_work_on_constructor_only_members()
    {
        var scheme = new DataScheme();
        scheme.ForType<PositionalRecord>()
            .Property(r => r.Count).Range(3, 3)
            .Property(r => r.Name).Construct(r => $"count-{r.Count}");

        Assert.Equal("count-3", new SimpleDataGenerator(scheme, seed: 1).GenerateForType<PositionalRecord>().Name);
    }

    [Fact]
    public void Init_only_and_required_members_are_set()
    {
        var scheme = new DataScheme();
        scheme.ForType<InitOnly>().Property(i => i.Number).Range(9, 9).Property(i => i.Label).Template("label");

        var value = new SimpleDataGenerator(scheme, seed: 1).GenerateForType<InitOnly>();

        Assert.NotEmpty(value.Name);
        Assert.Equal(9, value.Number);
        Assert.Equal("label", value.Label);
    }

    [Fact]
    public void Type_without_public_constructor_fails_clearly()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new SimpleDataGenerator().GenerateForType<NoPublicConstructor>());

        Assert.Contains(nameof(NoPublicConstructor), error.Message);
    }

    [Fact]
    public void Abstract_type_fails_clearly()
        => Assert.Throws<InvalidOperationException>(() => new SimpleDataGenerator().GenerateForType<EntityBase>());

    [Fact]
    public void Self_referencing_types_are_cut_off()
    {
        var employee = new SimpleDataGenerator(null, seed: 1).GenerateForType<Employee>();

        Assert.NotNull(employee.Manager);
        Assert.Null(employee.Manager!.Manager);
        Assert.Empty(employee.Manager.Reports);
        Assert.NotEmpty(employee.Reports);
        Assert.All(employee.Reports, r => Assert.Null(r.Manager));
    }

    [Fact]
    public void Recursion_depth_is_configurable()
    {
        var employee = new SimpleDataGenerator(null, new DataGeneratorOptions { Seed = 1, MaxRecursionDepth = 4 }).GenerateForType<Employee>();

        Assert.NotNull(employee.Manager!.Manager!.Manager);
        Assert.Null(employee.Manager.Manager.Manager!.Manager);
    }

    [Fact]
    public void Supported_collection_types_are_filled()
    {
        var scheme = new DataScheme();
        scheme.ForType<Collections>()
            .Property(c => c.Array).Count(3, 3)
            .Property(c => c.List).Count(3, 3)
            .Property(c => c.Enumerable).Count(3, 3)
            .Property(c => c.ReadOnlyList).Count(3, 3)
            .Property(c => c.Set).Count(3, 3).Range(1, 1_000_000)
            .Property(c => c.Objects).Count(3, 3)
            .Property(c => c.NullableItems).Count(3, 3);

        var value = new SimpleDataGenerator(scheme, seed: 1).GenerateForType<Collections>();

        Assert.Equal(3, value.Array.Length);
        Assert.Equal(3, value.List.Count);
        Assert.Equal(3, value.Enumerable.Count());
        Assert.Equal(3, value.ReadOnlyList.Count);
        Assert.Equal(3, value.Set.Count);
        Assert.Equal(3, value.Objects.Count);
        Assert.All(value.Objects, a => Assert.NotEmpty(a.City));
        Assert.All(value.NullableItems, i => Assert.NotNull(i));
    }

    [Fact]
    public void Unsupported_collection_fails_clearly_and_can_be_ignored()
    {
        var error = Assert.Throws<NotSupportedException>(() => new SimpleDataGenerator().GenerateForType<WithDictionary>());
        Assert.Contains("Map", error.Message);
        Assert.Contains("Ignore", error.Message);

        var scheme = new DataScheme();
        scheme.ForType<WithDictionary>().Ignore(w => w.Map);
        Assert.Empty(new SimpleDataGenerator(scheme, seed: 1).GenerateForType<WithDictionary>().Map);
    }

    [Fact]
    public void Rules_of_a_base_type_apply_to_derived_types()
    {
        var scheme = new DataScheme();
        scheme.ForType<EntityBase>().Property(e => e.Code).Template("BASE");

        var product = new SimpleDataGenerator(scheme, seed: 1).GenerateForType<Product>();

        Assert.Equal("BASE", product.Code);
        Assert.NotEmpty(product.Title);
    }

    [Fact]
    public void Structs_can_be_generated_as_root()
    {
        var point = new SimpleDataGenerator(null, seed: 1).GenerateForType<PlainPoint>();
        var points = new SimpleDataGenerator(null, seed: 1).GenerateForType<PlainPoint>(50);

        Assert.InRange(point.X, 0, 1000);
        Assert.True(points.Select(p => p.X).Distinct().Count() > 1);
    }

    [Fact]
    public void Coerce_converts_common_mismatches()
    {
        Assert.Equal(5L, TypeAccessor.Coerce(5, typeof(long)));
        Assert.Equal(5, TypeAccessor.Coerce(5L, typeof(int?)));
        Assert.Equal(Level.Medium, TypeAccessor.Coerce("medium", typeof(Level)));
        Assert.Equal(Level.High, TypeAccessor.Coerce(2L, typeof(Level)));
        Assert.Equal(Guid.Empty, TypeAccessor.Coerce(Guid.Empty.ToString(), typeof(Guid)));
        Assert.Equal(new DateOnly(2020, 2, 3), TypeAccessor.Coerce(new DateTime(2020, 2, 3), typeof(DateOnly)));
        Assert.Null(TypeAccessor.Coerce(null, typeof(int)));
        Assert.Equal(0, TypeAccessor.Arg<int>(null));
        Assert.Equal(0, TypeAccessor.Arg<int>(TypeAccessor.Skipped));
    }

    public struct PlainPoint
    {
        public int X { get; set; }
        public int Y { get; set; }
    }
}
