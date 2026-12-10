using Akov.DataGenerator.FluentSyntax;
using Akov.DataGenerator.Metadata;
using Akov.DataGenerator.SourceGenerator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Akov.DataGenerator.Tests;

public class SourceGeneratorTests
{
    [Fact]
    public void Generatable_types_get_a_generated_accessor_and_others_a_reflection_one()
    {
        Assert.True(TypeAccessors.Get(typeof(GeneratedOrder)).IsGenerated);
        Assert.True(TypeAccessors.Get(typeof(GeneratedLine)).IsGenerated);
        Assert.True(TypeAccessors.Get(typeof(GeneratedRecord)).IsGenerated);
        Assert.True(TypeAccessors.Get(typeof(GeneratedInitOnly)).IsGenerated);
        Assert.True(TypeAccessors.Get(typeof(GeneratedPoint)).IsGenerated);
        Assert.False(TypeAccessors.Get(typeof(ReflectedOrder)).IsGenerated);
    }

    [Fact]
    public void Generated_and_reflection_accessors_describe_a_type_the_same_way()
    {
        var generated = TypeAccessors.Get(typeof(GeneratedOrder)).Properties;
        var reflected = TypeAccessors.Get(typeof(ReflectedOrder)).Properties;

        Assert.Equal(reflected.Select(p => p.Name), generated.Select(p => p.Name));
        Assert.Equal(reflected.Select(p => p.IsNullable), generated.Select(p => p.IsNullable));
        Assert.Equal(
            reflected.Select(p => p.Type.Name.Replace("Reflected", "")),
            generated.Select(p => p.Type.Name.Replace("Generated", "")));
        Assert.Equal(typeof(GeneratedLine), generated.Single(p => p.Name == "Lines").ElementType);
        Assert.NotNull(generated.Single(p => p.Name == "Codes").CollectionFactory);
    }

    [Fact]
    public void Generated_and_reflection_paths_produce_the_same_data()
    {
        var generatedScheme = new DataScheme();
        generatedScheme.ForType<GeneratedOrder>()
            .Ignore(o => o.Kept)
            .Property(o => o.Customer).Template("[resource:Companies]")
            .Property(o => o.Quantity).Range(1, 9)
            .Property(o => o.Discount).Nullable(0.4)
            .Property(o => o.Lines).Count(1, 4)
            .Property(o => o.Tags).Count(0, 3);

        var reflectedScheme = new DataScheme();
        reflectedScheme.ForType<ReflectedOrder>()
            .Ignore(o => o.Kept)
            .Property(o => o.Customer).Template("[resource:Companies]")
            .Property(o => o.Quantity).Range(1, 9)
            .Property(o => o.Discount).Nullable(0.4)
            .Property(o => o.Lines).Count(1, 4)
            .Property(o => o.Tags).Count(0, 3);

        var generated = new SimpleDataGenerator(generatedScheme, seed: 21).GenerateForType<GeneratedOrder>(100);
        var reflected = new SimpleDataGenerator(reflectedScheme, seed: 21).GenerateForType<ReflectedOrder>(100);

        Assert.Equal(TestHelpers.Json(reflected), TestHelpers.Json(generated));
        Assert.All(generated, o => Assert.Equal("kept", o.Kept));
        Assert.Contains(generated, o => o.Discount is null);
        Assert.Contains(generated, o => o.Discount is not null);
    }

    [Fact]
    public void Generated_record_init_only_and_struct_types_work()
    {
        var scheme = new DataScheme();
        scheme.ForType<GeneratedRecord>()
            .Property(r => r.Count).Range(4, 4)
            .Property(r => r.Name).Construct(r => $"count-{r.Count}")
            .Property(r => r.Extra).Template("extra");
        scheme.ForType<GeneratedInitOnly>().Property(i => i.Number).Range(6, 6).Property(i => i.Label).Template("label");
        scheme.ForType<GeneratedPoint>().Property(p => p.X).Range(2, 2).Property(p => p.Y).Range(3, 3);
        var generator = new SimpleDataGenerator(scheme, seed: 1);

        var record = generator.GenerateForType<GeneratedRecord>();
        var initOnly = generator.GenerateForType<GeneratedInitOnly>();
        var point = generator.GenerateForType<GeneratedPoint>();

        Assert.Equal(("count-4", 4, "extra"), (record.Name, record.Count, record.Extra));
        Assert.NotEmpty(initOnly.Name);
        Assert.Equal((6, "label"), (initOnly.Number, initOnly.Label));
        Assert.Equal((2, 3), (point.X, point.Y));
    }

    private static (GeneratorDriverRunResult Result, Compilation Output) Run(string source)
    {
        var references = AppDomain.CurrentDomain.GetAssemblies()
            .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location))
            .Select(a => MetadataReference.CreateFromFile(a.Location))
            .Append(MetadataReference.CreateFromFile(typeof(GeneratableAttribute).Assembly.Location));

        var compilation = CSharpCompilation.Create(
            "GeneratorTest",
            [CSharpSyntaxTree.ParseText(source)],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(new AccessorGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        return (driver.GetRunResult(), output);
    }

    [Fact]
    public void Generated_source_compiles_without_errors_for_varied_shapes()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using Akov.DataGenerator;

            namespace Sample
            {
                public enum Kind { A, B }

                [Generatable]
                public class Plain
                {
                    public string Name { get; set; } = "";
                    public string? Optional { get; set; }
                    public int? Number { get; set; }
                    public Kind Kind { get; set; }
                    public Dictionary<string, int> Map { get; set; } = new();
                    public IReadOnlyList<Nested.Inner> Inner { get; set; } = Array.Empty<Nested.Inner>();
                    public ISet<Guid> Ids { get; set; } = new HashSet<Guid>();
                    public string Computed => Name;
                    public string PrivateSet { get; private set; } = "";
                    public static string Static { get; set; } = "";
                    public string this[int index] => Name;
                }

                [Generatable]
                public record Positional(string Name, DateOnly Day, List<int[]> Jagged);

                [Generatable]
                public record struct Point(int X, int Y);

                [Generatable]
                internal sealed class Derived : Plain
                {
                    public required string Extra { get; init; }
                    public Derived(int ignoredParameter) { }
                }

                public class Nested
                {
                    [Generatable]
                    public class Inner { public long Value { get; set; } }
                }
            }
            """;

        var (result, output) = Run(source);

        Assert.Empty(result.Diagnostics);
        Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        string generated = Assert.Single(result.GeneratedTrees).ToString();
        Assert.Contains("ModuleInitializer", generated);
        Assert.Contains("typeof(global::Sample.Plain)", generated);
        Assert.Contains("typeof(global::Sample.Nested.Inner)", generated);
        Assert.Contains("ToHashSet<global::System.Guid>", generated);
        Assert.Contains("\"Optional\", typeof(string), true", generated);
        Assert.Contains("\"Name\", typeof(string), false", generated);
        Assert.DoesNotContain("\"Computed\"", generated);
        Assert.DoesNotContain("\"PrivateSet\"", generated);
        Assert.DoesNotContain("\"Static\"", generated);
    }

    [Theory]
    [InlineData("public abstract class Bad { }", "abstract")]
    [InlineData("public class Bad<T> { }", "generic")]
    [InlineData("public class Bad { private Bad() { } }", "constructor")]
    [InlineData("public class Outer { [Generatable] private class Bad { } }", "public or internal")]
    public void Types_that_cannot_be_generated_are_reported_and_skipped(string declaration, string expected)
    {
        string attribute = declaration.Contains("[Generatable]") ? "" : "[Generatable] ";
        var (result, output) = Run($"using Akov.DataGenerator;\n{attribute}{declaration}");

        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("DG001", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains(expected, diagnostic.GetMessage());
        Assert.Empty(result.GeneratedTrees);
        Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void Nothing_is_generated_without_generatable_types()
    {
        var (result, _) = Run("public class Plain { public int Value { get; set; } }");

        Assert.Empty(result.GeneratedTrees);
        Assert.Empty(result.Diagnostics);
    }
}
