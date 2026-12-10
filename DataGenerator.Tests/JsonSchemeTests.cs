using Akov.DataGenerator.EdgeCases;
using Akov.DataGenerator.FluentSyntax;
using Akov.DataGenerator.Generators;
using Akov.DataGenerator.Schema;

namespace Akov.DataGenerator.Tests;

public class JsonSchemeTests
{
    private const string StudentScheme = """
        {
          // comments and trailing commas are allowed
          "types": {
            "Student": {
              "properties": {
                "Id": "guid",
                "FirstName": { "type": "string", "template": "[resource:Firstnames]" },
                "LastName": { "type": "string", "template": "[resource:Lastnames]", "nullable": 0.25 },
                "Email": { "type": "string", "generator": "email" },
                "Year": { "type": "int", "min": 1, "max": 5 },
                "Score": { "type": "double", "min": 0, "max": 1 },
                "Degree": { "type": "string", "oneOf": ["Bachelor", "Master", "Doctor"] },
                "BirthDay": { "type": "date", "minDate": "1990-01-01", "maxDate": "1990-12-31" },
                "Tags": { "type": "string[]", "minCount": 2, "maxCount": 3, "template": "[oneof:a,b]" },
                "Contact": "Contact",
                "Courses": { "type": "Course[]", "minCount": 1, "maxCount": 2 },
                "Secret": { "type": "string", "ignore": true },
              }
            },
            "Contact": { "properties": { "Phone": { "generator": "phone", "phoneMask": "## ##" }, "City": "string" } },
            "Course": { "properties": { "Name": { "template": "course-[number:1-9]" }, "Credits": { "type": "int", "min": 1, "max": 10 } } }
          }
        }
        """;

    [Fact]
    public void Records_are_generated_from_a_scheme_without_clr_types()
    {
        var generator = new SimpleDataGenerator(DataScheme.FromJson(StudentScheme), seed: 42);

        var students = generator.GenerateRecords("Student", 200);

        Assert.All(students, s =>
        {
            Assert.IsType<Guid>(s["Id"]);
            Assert.InRange((int)s["Year"]!, 1, 5);
            Assert.InRange((double)s["Score"]!, 0, 1);
            Assert.Contains(s["Degree"], new object[] { "Bachelor", "Master", "Doctor" });
            Assert.InRange((DateOnly)s["BirthDay"]!, new DateOnly(1990, 1, 1), new DateOnly(1990, 12, 31));
            Assert.Contains("@", (string)s["Email"]!);
            Assert.False(s.ContainsKey("Secret"));

            var tags = Assert.IsType<List<object?>>(s["Tags"]);
            Assert.InRange(tags.Count, 2, 3);
            Assert.All(tags, t => Assert.Contains(t, new object[] { "a", "b" }));

            var contact = Assert.IsType<Dictionary<string, object?>>(s["Contact"]);
            Assert.Matches(@"^\d\d \d\d$", (string)contact["Phone"]!);
            Assert.NotEmpty((string)contact["City"]!);

            var courses = Assert.IsType<List<object?>>(s["Courses"]);
            Assert.InRange(courses.Count, 1, 2);
            Assert.All(courses, c => Assert.Matches(@"^course-\d$", (string)((Dictionary<string, object?>)c!)["Name"]!));
        });

        Assert.InRange(students.Count(s => s["LastName"] is null) / 200.0, 0.15, 0.35);
        Assert.Equal(["Id", "FirstName", "LastName", "Email", "Year", "Score", "Degree", "BirthDay", "Tags", "Contact", "Courses"], students[0].Keys);
    }

    [Fact]
    public void Records_are_deterministic()
    {
        var first = new SimpleDataGenerator(DataScheme.FromJson(StudentScheme), seed: 5).GenerateRecords("Student", 20);
        var second = new SimpleDataGenerator(DataScheme.FromJson(StudentScheme), seed: 5).GenerateRecords("Student", 20);

        Assert.Equal(Akov.DataGenerator.Tool.RecordWriter.ToJson(first, false), Akov.DataGenerator.Tool.RecordWriter.ToJson(second, false));
    }

    [Fact]
    public void Record_report_lists_fired_rules()
    {
        const string json = """
            { "types": { "T": { "properties": {
                "A": { "type": "int", "nullable": 1 },
                "B": { "type": "string[]", "minCount": 2, "maxCount": 2, "edgeCases": 1 },
                "C": { "type": "string", "edgeCases": { "probability": 1, "packs": ["injection"] } }
            } } } }
            """;

        var result = new SimpleDataGenerator(DataScheme.FromJson(json), seed: 1).GenerateRecordWithReport("T");

        Assert.Null(result.Value["A"]);
        Assert.Contains(result.FiredRules, r => r is { Path: "T.A", RuleName: "Nulls" });
        Assert.Equal(2, result.FiredRules.Count(r => r.Path.StartsWith("T.B[") && r.RuleName.StartsWith("EdgeCase.")));
        Assert.Contains(result.FiredRules, r => r is { Path: "T.C", RuleName: "EdgeCase.Injection" });
        Assert.Contains(result.Value["C"], EdgeCasePack.Injection.GetValues(typeof(string)));
    }

    [Fact]
    public void Self_referencing_scheme_types_are_cut_off()
    {
        const string json = """
            { "types": { "Node": { "properties": { "Name": "string", "Parent": "Node", "Children": { "type": "Node[]", "minCount": 1, "maxCount": 1 } } } } }
            """;

        var node = new SimpleDataGenerator(DataScheme.FromJson(json), seed: 1).GenerateRecord("Node");

        var parent = Assert.IsType<Dictionary<string, object?>>(node["Parent"]);
        Assert.Null(parent["Parent"]);
        Assert.Empty((List<object?>)parent["Children"]!);
    }

    [Theory]
    [InlineData("not json", "not valid JSON")]
    [InlineData("[]", "must be a JSON object")]
    [InlineData("{}", "\"types\"")]
    [InlineData("""{ "types": { "T": {} } }""", "\"properties\"")]
    [InlineData("""{ "types": {}, "extra": 1 }""", "Unknown scheme field \"extra\"")]
    [InlineData("""{ "types": { "T": { "properties": {}, "x": 1 } } }""", "Unknown field \"x\"")]
    [InlineData("""{ "types": { "T": { "properties": { "A": { "nullible": 0.1 } } } } }""", "Unknown field \"nullible\" in property \"T.A\"")]
    [InlineData("""{ "types": { "T": { "properties": { "A": { "min": "one" } } } } }""", "\"min\" of property \"T.A\"")]
    [InlineData("""{ "types": { "T": { "properties": { "A": { "minCount": 1.5 } } } } }""", "\"minCount\" of property \"T.A\"")]
    [InlineData("""{ "types": { "T": { "properties": { "A": { "oneOf": [[1]] } } } } }""", "\"oneOf\" of property \"T.A\"")]
    [InlineData("""{ "types": { "T": { "properties": { "A": { "edgeCases": { "packs": [] } } } } } }""", "probability")]
    [InlineData("""{ "types": { "T": { "properties": { "A": 5 } } } }""", "Property \"T.A\"")]
    public void Malformed_scheme_fails_with_a_precise_message(string json, string expected)
    {
        var error = Assert.Throws<FormatException>(() => DataScheme.FromJson(json));

        Assert.Contains(expected, error.Message);
    }

    [Theory]
    [InlineData("""{ "types": { "T": { "properties": { "A": "Missing" } } } }""", "Unknown type 'Missing' of property T.A")]
    [InlineData("""{ "types": { "T": { "properties": { "A": { "generator": "nope" } } } } }""", "Unknown generator 'nope'")]
    [InlineData("""{ "types": { "T": { "properties": { "A": { "edgeCases": { "probability": 0.1, "packs": ["nope"] } } } } } }""", "Unknown edge-case pack 'nope'")]
    [InlineData("""{ "types": { "T": { "properties": { "A": { "type": "int", "edgeCases": { "probability": 0.1, "packs": ["Unicode"] } } } } } }""", "has no values for type Int32")]
    [InlineData("""{ "types": { "T": { "properties": { "A": { "nullable": 0.7, "edgeCases": 0.7 } } } } }""", "should not be greater than 1")]
    [InlineData("""{ "types": { "T": { "properties": { "A": { "oneOf": [] } } } } }""", "is empty")]
    public void Invalid_rules_fail_when_the_type_is_first_generated(string json, string expected)
    {
        var generator = new SimpleDataGenerator(DataScheme.FromJson(json), seed: 1);

        var error = Assert.Throws<ArgumentException>(() => generator.GenerateRecord("T"));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void Unknown_record_type_lists_the_defined_types()
    {
        var generator = new SimpleDataGenerator(DataScheme.FromJson(StudentScheme));

        var error = Assert.Throws<ArgumentException>(() => generator.GenerateRecord("Teacher"));
        Assert.Contains("Student, Contact, Course", error.Message);
    }

    [Fact]
    public void Type_aliases_and_case_are_accepted()
    {
        const string json = """
            { "types": { "T": { "properties": {
                "A": "Integer", "B": "boolean", "C": "uuid", "D": "number", "E": "INT64", "F": "datetime", "G": "datetimeoffset",
                "H": "timespan", "I": "decimal", "J": "float", "K": "short", "L": "byte"
            } } } }
            """;

        var record = new SimpleDataGenerator(DataScheme.FromJson(json), seed: 1).GenerateRecord("T");

        Assert.Equal(
            [typeof(int), typeof(bool), typeof(Guid), typeof(double), typeof(long), typeof(DateTime), typeof(DateTimeOffset),
                typeof(TimeSpan), typeof(decimal), typeof(float), typeof(short), typeof(byte)],
            record.Values.Select(v => v!.GetType()));
    }

    [Fact]
    public void Scheme_binds_to_clr_types_by_name_and_can_be_refined_fluently()
    {
        const string json = """
            { "types": {
                "Address": { "properties": { "Street": { "template": "json street" }, "Number": { "min": 4, "max": 4 } } },
                "Akov.DataGenerator.Tests.Measurement": { "properties": { "Text": { "oneOf": ["full name match"] } } }
            } }
            """;
        var scheme = DataScheme.FromJson(json);
        scheme.ForType<Address>().Property(a => a.City).Template("fluent city");
        var generator = new SimpleDataGenerator(scheme, seed: 1);

        var address = generator.GenerateForType<Address>();

        Assert.Equal("json street", address.Street);
        Assert.Equal(4, address.Number);
        Assert.Equal("fluent city", address.City);
        Assert.Equal("full name match", generator.GenerateForType<Measurement>().Text);
    }

    [Fact]
    public void Binding_fails_for_properties_the_clr_type_does_not_have()
    {
        var scheme = DataScheme.FromJson("""{ "types": { "Address": { "properties": { "Zip": "string" } } } }""");

        var error = Assert.Throws<ArgumentException>(() => new SimpleDataGenerator(scheme).GenerateForType<Address>());
        Assert.Contains("Address.Zip", error.Message);
        Assert.Contains("Street", error.Message);
    }

    [Fact]
    public void Binding_nullable_to_a_non_nullable_clr_property_fails()
    {
        var scheme = DataScheme.FromJson("""{ "types": { "Address": { "properties": { "City": { "nullable": 0.5 } } } } }""");

        Assert.Throws<InvalidOperationException>(() => new SimpleDataGenerator(scheme).GenerateForType<Address>());
    }

    private static DataScheme FluentScheme()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Ignore(p => p.Untouched)
            .Property(p => p.FirstName).Template("[resource:Firstnames:3-5]")
            .Property(p => p.LastName).Template("[resource:Lastnames]").Nullable(0.25)
            .Property(p => p.Nickname).Length(3, 6)
            .Property(p => p.Email).UseGenerator(new EmailGenerator())
            .Property(p => p.Age).Range(18, 65).EdgeCases(0.2, EdgeCasePack.Boundaries)
            .Property(p => p.Score).Range(0.5, 9.5)
            .Property(p => p.Created).Range(new DateTime(2001, 1, 1), new DateTime(2002, 6, 30, 12, 0, 0))
            .Property(p => p.Level).FromCollection([Level.Low, Level.High])
            .Property(p => p.Optional).Nullable(0.5)
            .Property(p => p.Tags).Count(1, 4).Template("[resource:Nouns]").EdgeCases(0.3, EdgeCasePack.Unicode, EdgeCasePack.Whitespace)
            .Property(p => p.Addresses).Count(0, 2);
        scheme.ForType<Address>()
            .Property(a => a.Street).UseGenerator(new PhoneGenerator()).PhoneMask("## ##")
            .Property(a => a.Number).Range(1, 99);
        return scheme;
    }

    [Fact]
    public void Exported_scheme_reloads_to_identical_generation()
    {
        string json = FluentScheme().ToJson();

        var fromFluent = new SimpleDataGenerator(FluentScheme(), seed: 77).GenerateForType<Person>(100);
        var fromJson = new SimpleDataGenerator(DataScheme.FromJson(json), seed: 77).GenerateForType<Person>(100);

        Assert.Equal(TestHelpers.Json(fromFluent), TestHelpers.Json(fromJson));
    }

    [Fact]
    public void Export_is_stable_across_a_round_trip()
    {
        string json = FluentScheme().ToJson();
        var reloaded = DataScheme.FromJson(json);
        new SimpleDataGenerator(reloaded, seed: 1).GenerateForType<Person>();

        Assert.Equal(json, reloaded.ToJson());
    }

    [Fact]
    public void Export_describes_types_and_includes_referenced_ones()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>().Property(p => p.Age).Range(1, 2);

        string json = scheme.ToJson();

        Assert.Contains("\"Person\"", json);
        Assert.Contains("\"Address\"", json);
        Assert.Contains("\"type\": \"Address[]\"", json);
        Assert.Contains("\"type\": \"string[]\"", json);
        Assert.Contains("\"type\": \"date\"", json);
        Assert.Contains("\"Low\"", json);
        Assert.DoesNotContain("ReadOnly", json);
    }

    [Fact]
    public void Exported_clr_scheme_can_generate_records()
    {
        var generator = new SimpleDataGenerator(DataScheme.FromJson(FluentScheme().ToJson()), seed: 3);

        var person = generator.GenerateRecord("Person");

        Assert.InRange(((string)person["FirstName"]!).Length, 3, 5);
        Assert.Contains(person["Level"], new object[] { "Low", "High" });
        Assert.False(person.ContainsKey("Untouched"));
        Assert.IsType<List<object?>>(person["Addresses"]);
    }

    [Fact]
    public void Export_refuses_code_rules_unless_asked_to_skip_them()
    {
        var scheme = new DataScheme();
        scheme.ForType<Person>()
            .Property(p => p.Email).Construct(p => p.FirstName)
            .Property(p => p.Nickname).Decorate(v => v)
            .Property(p => p.Age).GenerationRule("Custom", 0.1, _ => 1)
            .Property(p => p.FirstName).UseGenerator(new ConstantGenerator("x"));

        var error = Assert.Throws<NotSupportedException>(() => scheme.ToJson());
        Assert.Contains("Person.Email: calculated property", error.Message);
        Assert.Contains("Person.Nickname: decorator", error.Message);
        Assert.Contains("Person.Age: generation rule 'Custom'", error.Message);
        Assert.Contains("Person.FirstName: custom generator ConstantGenerator", error.Message);

        string json = scheme.ToJson(new SchemeJsonOptions { SkipCodeRules = true });
        Assert.Contains("\"Person\"", json);
    }

    [Fact]
    public void Custom_generators_and_packs_round_trip_by_name()
    {
        var options = new SchemeJsonOptions();
        options.Generators["constant"] = new ConstantGenerator("named");
        options.EdgeCasePacks.Add(new EdgeCasePack("Money", type => type == typeof(int) ? [-1] : []));

        var scheme = new DataScheme();
        scheme.ForType<Measurement>()
            .Property(m => m.Text).UseGenerator(options.Generators["constant"]).ValueRule("Flag", true).ValueRule("Size", 3)
            .Property(m => m.Value).EdgeCases(1, options.EdgeCasePacks[0]);

        string json = scheme.ToJson(options);
        var value = new SimpleDataGenerator(DataScheme.FromJson(json, options), seed: 1).GenerateForType<Measurement>();

        Assert.Contains("\"generator\": \"constant\"", json);
        Assert.Contains("\"Money\"", json);
        Assert.Contains("\"Flag\": true", json);
        Assert.Equal("named", value.Text);
        Assert.Equal(-1, value.Value);
        Assert.Throws<NotSupportedException>(() => scheme.ToJson(new SchemeJsonOptions()));
    }

    [Fact]
    public void Scheme_can_be_loaded_from_a_file()
    {
        string path = Path.Combine(Path.GetTempPath(), $"scheme-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, StudentScheme);
        try
        {
            Assert.Equal(["Student", "Contact", "Course"], DataScheme.FromJsonFile(path).DefinedTypeNames);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
