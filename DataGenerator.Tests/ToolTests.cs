using System.Text.Json;
using Akov.DataGenerator.Tool;

namespace Akov.DataGenerator.Tests;

public sealed class ToolTests : IDisposable
{
    private const string Scheme = """
        { "types": {
            "Order": { "properties": {
                "Id": "guid",
                "Customer": { "template": "[resource:Companies]" },
                "Total": { "type": "decimal", "min": 1, "max": 100 },
                "Paid": "bool",
                "Note": { "type": "string", "nullable": 0.5, "edgeCases": { "probability": 0.5, "packs": ["Injection", "Whitespace"] } },
                "Lines": { "type": "Line[]", "minCount": 1, "maxCount": 2 }
            } },
            "Line": { "properties": { "Sku": { "template": "SKU-[number:100-999]" }, "Quantity": { "type": "int", "min": 1, "max": 5 } } }
        } }
        """;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"datagen-tool-{Guid.NewGuid():N}");
    private readonly string _schemePath;

    public ToolTests()
    {
        Directory.CreateDirectory(_directory);
        _schemePath = Path.Combine(_directory, "scheme.json");
        File.WriteAllText(_schemePath, Scheme);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static async Task<(int Code, string Out, string Error)> Cli(string[] args, string input = "")
    {
        var output = new StringWriter();
        var error = new StringWriter();
        int code = await Akov.DataGenerator.Tool.Cli.RunAsync(args, new StringReader(input), output, error);
        return (code, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task Generate_writes_json_and_reports_the_seed()
    {
        var (code, output, error) = await Cli(["generate", "--scheme", _schemePath, "--type", "Order", "--count", "3", "--seed", "42"]);

        Assert.Equal(0, code);
        Assert.Equal("seed: 42", error.Trim());
        using var document = JsonDocument.Parse(output);
        Assert.Equal(3, document.RootElement.GetArrayLength());
        var first = document.RootElement[0];
        Assert.True(Guid.TryParse(first.GetProperty("Id").GetString(), out _));
        Assert.InRange(first.GetProperty("Total").GetDecimal(), 1, 100);
        Assert.StartsWith("SKU-", first.GetProperty("Lines")[0].GetProperty("Sku").GetString());
    }

    [Fact]
    public async Task Generate_is_deterministic_and_seed_sensitive()
    {
        string[] args = ["generate", "--scheme", _schemePath, "--type", "Order", "--count", "20", "--seed", "7"];

        var first = await Cli(args);
        var second = await Cli(args);
        var other = await Cli([.. args[..^1], "8"]);

        Assert.Equal(first.Out, second.Out);
        Assert.NotEqual(first.Out, other.Out);
    }

    [Fact]
    public async Task Generate_without_seed_reports_a_replayable_seed()
    {
        var first = await Cli(["generate", "--scheme", _schemePath, "--type", "Line", "--count", "5"]);
        string seed = first.Error.Trim()["seed: ".Length..];
        var replay = await Cli(["generate", "--scheme", _schemePath, "--type", "Line", "--count", "5", "--seed", seed]);

        Assert.Equal(first.Out, replay.Out);
    }

    [Fact]
    public async Task Generate_reads_the_scheme_from_stdin_and_defaults_the_only_type()
    {
        const string single = """{ "types": { "Only": { "properties": { "Value": { "type": "int", "min": 3, "max": 3 } } } } }""";

        var (code, output, _) = await Cli(["generate", "--scheme", "-", "--count", "1", "--format", "csv"], single);

        Assert.Equal(0, code);
        Assert.Equal(["Value", "3"], output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    [Fact]
    public async Task Csv_escapes_values_and_writes_nested_data_as_json()
    {
        var (_, output, _) = await Cli(["generate", "--scheme", _schemePath, "--type", "Order", "--count", "40", "--seed", "3", "--format", "csv"]);

        var records = ParseCsv(output);
        Assert.Equal(41, records.Count);
        Assert.Equal(["Id", "Customer", "Total", "Paid", "Note", "Lines"], records[0]);
        Assert.All(records, r => Assert.Equal(6, r.Count));
        Assert.All(records.Skip(1), r => Assert.Equal(JsonValueKind.Array, JsonDocument.Parse(r[5]).RootElement.ValueKind));
        Assert.All(records.Skip(1), r => Assert.Contains(r[3], new[] { "true", "false" }));
        Assert.Contains(records.Skip(1), r => r[4].Contains('\n') || r[4].Contains(',') || r[4].Contains('"'));
    }

    [Fact]
    public async Task Sql_writes_escaped_insert_statements()
    {
        var (_, output, _) = await Cli(["generate", "--scheme", _schemePath, "--type", "Order", "--count", "40", "--seed", "3", "--format", "sql"]);

        var statements = output.Split(");" + Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(40, statements.Length);
        Assert.All(statements, s => Assert.StartsWith("INSERT INTO \"Order\" (\"Id\", \"Customer\", \"Total\", \"Paid\", \"Note\", \"Lines\") VALUES (", s));
        Assert.Contains(statements, s => s.Contains(", NULL, "));
        Assert.Contains(statements, s => s.Contains("TRUE") || s.Contains("FALSE"));
        // Every quote inside a literal is doubled: removing the doubled ones leaves an even number of delimiters.
        Assert.All(statements, s => Assert.Equal(0, s.Replace("''", "").Count(c => c == '\'') % 2));
        Assert.Contains(statements, s => s.Contains("'' OR ''1''=''1") || s.Contains("DROP TABLE"));
    }

    [Fact]
    public async Task Output_and_report_can_be_written_to_files()
    {
        string outputPath = Path.Combine(_directory, "out.json");
        string reportPath = Path.Combine(_directory, "report.json");

        var (code, output, _) = await Cli(["generate", "--scheme", _schemePath, "--type", "Order", "--count", "30", "--seed", "1",
            "--output", outputPath, "--report", reportPath]);

        Assert.Equal(0, code);
        Assert.Empty(output);
        Assert.Equal(30, JsonDocument.Parse(File.ReadAllText(outputPath)).RootElement.GetArrayLength());
        var report = JsonDocument.Parse(File.ReadAllText(reportPath)).RootElement;
        Assert.True(report.GetArrayLength() > 0);
        Assert.All(report.EnumerateArray(), r =>
        {
            Assert.Matches(@"^\[\d+\]Order\.Note$", r.GetProperty("path").GetString()!);
            Assert.Contains(r.GetProperty("rule").GetString(), new[] { "Nulls", "EdgeCase.Injection", "EdgeCase.Whitespace" });
        });
    }

    [Fact]
    public async Task Validate_reports_types_or_the_error()
    {
        var valid = await Cli(["validate", "--scheme", _schemePath]);
        var invalid = await Cli(["validate", "--scheme", "-"], """{ "types": { "T": { "properties": { "A": "Missing" } } } }""");

        Assert.Equal(0, valid.Code);
        Assert.Contains("Order, Line", valid.Out);
        Assert.Equal(1, invalid.Code);
        Assert.Contains("Unknown type 'Missing'", invalid.Error);
    }

    [Theory]
    [InlineData(new[] { "generate" }, "--scheme is required")]
    [InlineData(new[] { "generate", "--scheme" }, "requires a value")]
    [InlineData(new[] { "generate", "--scheme", "missing.json" }, "missing.json")]
    [InlineData(new[] { "generate", "--scheme", "-", "--bogus", "1" }, "Unknown option --bogus")]
    [InlineData(new[] { "generate", "--scheme", "-", "--count", "many" }, "--count must be an integer")]
    [InlineData(new[] { "generate", "--scheme", "-", "--count", "-1" }, "Count must be between")]
    [InlineData(new[] { "generate", "--scheme", "-", "--format", "xml" }, "Unknown format 'xml'")]
    [InlineData(new[] { "generate", "--scheme", "-" }, "choose one of: A, B")]
    [InlineData(new[] { "generate", "--scheme", "-", "--type", "C" }, "is not defined in the scheme")]
    [InlineData(new[] { "frobnicate" }, "Unknown command 'frobnicate'")]
    public async Task Bad_input_exits_with_one_and_explains(string[] args, string expected)
    {
        const string twoTypes = """{ "types": { "A": { "properties": {} }, "B": { "properties": {} } } }""";

        var (code, _, error) = await Cli(args, twoTypes);

        Assert.Equal(1, code);
        Assert.Contains(expected, error);
    }

    [Fact]
    public async Task Help_and_reference_are_printed()
    {
        var help = await Cli(["--help"]);
        var reference = await Cli(["reference"]);
        var none = await Cli([]);

        Assert.Equal(0, help.Code);
        Assert.Contains("datagen generate", help.Out);
        Assert.Equal(1, none.Code);
        Assert.Equal(0, reference.Code);
        Assert.Contains("## JSON scheme", reference.Out);
        Assert.Contains("Boundaries", reference.Out);
    }

    [Fact]
    public void Scheme_example_in_the_reference_is_valid()
    {
        string reference = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "llms.txt"));
        int start = reference.IndexOf("```json", StringComparison.Ordinal) + "```json".Length;
        string example = reference[start..reference.IndexOf("```", start, StringComparison.Ordinal)];

        Assert.Equal(["Student", "Contact", "Course"], GenerateCommand.Validate(example));
    }

    [Fact]
    public void Json_writer_handles_special_values()
    {
        var record = new Dictionary<string, object?>
        {
            ["nan"] = double.NaN, ["inf"] = float.PositiveInfinity, ["date"] = new DateOnly(2020, 2, 3), ["time"] = TimeSpan.FromHours(1),
            ["instant"] = new DateTime(2020, 2, 3, 4, 5, 6), ["null"] = null, ["text"] = "a\0b \"q\" 😀", ["big"] = decimal.MaxValue
        };

        using var document = JsonDocument.Parse(RecordWriter.ToJson(record, indented: false));
        var root = document.RootElement;

        Assert.Equal("NaN", root.GetProperty("nan").GetString());
        Assert.Equal("Infinity", root.GetProperty("inf").GetString());
        Assert.Equal("2020-02-03", root.GetProperty("date").GetString());
        Assert.Equal("01:00:00", root.GetProperty("time").GetString());
        Assert.Equal("2020-02-03T04:05:06.000", root.GetProperty("instant").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("null").ValueKind);
        Assert.Equal("a\0b \"q\" 😀", root.GetProperty("text").GetString());
        Assert.Equal(decimal.MaxValue, root.GetProperty("big").GetDecimal());
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "llms.txt")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("llms.txt not found above the test directory.");
    }

    private static List<List<string>> ParseCsv(string text)
    {
        var records = new List<List<string>>();
        var record = new List<string>();
        var field = new System.Text.StringBuilder();
        bool quoted = false;

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else field.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { record.Add(field.ToString()); field.Clear(); }
            else if (c == '\n')
            {
                record.Add(field.ToString().TrimEnd('\r'));
                field.Clear();
                records.Add(record);
                record = [];
            }
            else field.Append(c);
        }

        return records;
    }
}
