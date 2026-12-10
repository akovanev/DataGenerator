using System.Text.Json;
using Akov.DataGenerator.Tool;

namespace Akov.DataGenerator.Tests;

public class McpServerTests
{
    private const string Scheme = """{ "types": { "Item": { "properties": { "Name": { "template": "item-[number:1-9]" }, "Note": { "type": "string", "nullable": 1 } } } } }""";

    private static JsonElement Send(McpServer server, object message)
    {
        string? response = server.HandleMessage(JsonSerializer.Serialize(message));
        Assert.NotNull(response);
        Assert.DoesNotContain('\n', response);
        return JsonDocument.Parse(response).RootElement;
    }

    private static JsonElement Call(McpServer server, string tool, object arguments)
        => Send(server, new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments } }).GetProperty("result");

    private static string[] Texts(JsonElement result)
        => result.GetProperty("content").EnumerateArray().Select(c => c.GetProperty("text").GetString()!).ToArray();

    [Fact]
    public void Initialize_negotiates_the_protocol_version_and_declares_tools()
    {
        var server = new McpServer();

        var known = Send(server, new { jsonrpc = "2.0", id = "a", method = "initialize", @params = new { protocolVersion = "2024-11-05" } });
        var unknown = Send(server, new { jsonrpc = "2.0", id = 2, method = "initialize", @params = new { protocolVersion = "1999-01-01" } });

        Assert.Equal("a", known.GetProperty("id").GetString());
        Assert.Equal("2.0", known.GetProperty("jsonrpc").GetString());
        Assert.Equal("2024-11-05", known.GetProperty("result").GetProperty("protocolVersion").GetString());
        Assert.Equal("2025-06-18", unknown.GetProperty("result").GetProperty("protocolVersion").GetString());
        Assert.Equal(JsonValueKind.Object, known.GetProperty("result").GetProperty("capabilities").GetProperty("tools").ValueKind);
        Assert.Equal("datagen", known.GetProperty("result").GetProperty("serverInfo").GetProperty("name").GetString());
        Assert.Equal("3.0.0", known.GetProperty("result").GetProperty("serverInfo").GetProperty("version").GetString());
    }

    [Fact]
    public void Tools_are_listed_with_input_schemas()
    {
        var tools = Send(new McpServer(), new { jsonrpc = "2.0", id = 1, method = "tools/list" }).GetProperty("result").GetProperty("tools");

        Assert.Equal(["generate_data", "validate_scheme", "get_scheme_reference"], tools.EnumerateArray().Select(t => t.GetProperty("name").GetString()));
        Assert.All(tools.EnumerateArray(), t =>
        {
            Assert.NotEmpty(t.GetProperty("description").GetString()!);
            Assert.Equal("object", t.GetProperty("inputSchema").GetProperty("type").GetString());
        });
        var generate = tools[0].GetProperty("inputSchema");
        Assert.Equal(["scheme"], generate.GetProperty("required").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(["scheme", "type", "count", "seed", "format", "report"], generate.GetProperty("properties").EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public void Generate_data_accepts_the_scheme_as_object_or_string_and_is_deterministic()
    {
        var server = new McpServer();
        var asObject = Call(server, "generate_data", new { scheme = JsonDocument.Parse(Scheme).RootElement, count = 4, seed = 11 });
        var asString = Call(server, "generate_data", new { scheme = Scheme, count = 4, seed = 11, type = "Item" });

        Assert.False(asObject.GetProperty("isError").GetBoolean());
        Assert.Equal(Texts(asObject), Texts(asString));
        Assert.Equal("seed: 11", Texts(asObject)[1]);
        var records = JsonDocument.Parse(Texts(asObject)[0]).RootElement;
        Assert.Equal(4, records.GetArrayLength());
        Assert.Matches(@"^item-\d$", records[0].GetProperty("Name").GetString()!);
    }

    [Fact]
    public void Generate_data_defaults_and_report()
    {
        var result = Call(new McpServer(), "generate_data", new { scheme = Scheme, report = true, format = "csv" });
        var texts = Texts(result);

        Assert.Equal(11, texts[0].Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Matches(@"^seed: \d+$", texts[1]);
        Assert.StartsWith("fired rules: [", texts[2]);
        Assert.Contains("\"path\":\"[0]Item.Note\"", texts[2]);
        Assert.Contains("\"rule\":\"Nulls\"", texts[2]);
    }

    [Theory]
    [InlineData("""{ "count": 1 }""", "\"scheme\" argument is required")]
    [InlineData("""{ "scheme": "{ \"types\": { \"T\": { \"properties\": { \"A\": { \"bogus\": 1 } } } } }" }""", "Unknown field \"bogus\"")]
    [InlineData("""{ "scheme": { "types": { "T": { "properties": {} } } }, "count": 10001 }""", "must not exceed 10000")]
    [InlineData("""{ "scheme": { "types": { "T": { "properties": {} } } }, "count": "ten" }""", "must be an integer")]
    [InlineData("""{ "scheme": { "types": { "T": { "properties": {} } } }, "format": "yaml" }""", "Unknown format 'yaml'")]
    public void Tool_failures_are_returned_as_error_results(string arguments, string expected)
    {
        var result = Call(new McpServer(), "generate_data", JsonDocument.Parse(arguments).RootElement);

        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Contains(expected, Assert.Single(Texts(result)));
    }

    [Fact]
    public void Validate_scheme_and_reference_tools_work()
    {
        var server = new McpServer();

        Assert.Equal("The scheme is valid. Types: Item.", Texts(Call(server, "validate_scheme", new { scheme = Scheme }))[0]);
        var invalid = Call(server, "validate_scheme", new { scheme = """{ "types": { "T": { "properties": { "A": "Nope" } } } }""" });
        Assert.True(invalid.GetProperty("isError").GetBoolean());
        Assert.Contains("Unknown type 'Nope'", Texts(invalid)[0]);
        Assert.Contains("## JSON scheme", Texts(Call(server, "get_scheme_reference", new { }))[0]);
    }

    [Fact]
    public void File_placeholders_are_disabled_unless_allowed()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "TestData", "words.txt");
        var scheme = new { types = new { T = new { properties = new { A = new { template = $"[file:{path}]" } } } } };

        var denied = Texts(Call(new McpServer(), "generate_data", new { scheme, count = 1 }))[0];
        var allowed = Texts(Call(new McpServer(allowFiles: true), "generate_data", new { scheme, count = 1 }))[0];

        Assert.Equal($"[file:{path}]", JsonDocument.Parse(denied).RootElement[0].GetProperty("A").GetString());
        Assert.Contains(JsonDocument.Parse(allowed).RootElement[0].GetProperty("A").GetString(), new[] { "Alpha", "Beta", "Gamma", "Delta", "Epsilon" });
    }

    [Fact]
    public void Protocol_errors_use_json_rpc_codes()
    {
        var server = new McpServer();

        Assert.Equal(-32700, JsonDocument.Parse(server.HandleMessage("{not json")!).RootElement.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(-32600, JsonDocument.Parse(server.HandleMessage("[1]")!).RootElement.GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(-32601, Send(server, new { jsonrpc = "2.0", id = 1, method = "resources/list" }).GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(-32602, Send(server, new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = "nope" } }).GetProperty("error").GetProperty("code").GetInt32());
        Assert.Equal(JsonValueKind.Object, Send(server, new { jsonrpc = "2.0", id = 5, method = "ping" }).GetProperty("result").ValueKind);
    }

    [Fact]
    public void Notifications_get_no_response()
    {
        var server = new McpServer();

        Assert.Null(server.HandleMessage("""{ "jsonrpc": "2.0", "method": "notifications/initialized" }"""));
        Assert.Null(server.HandleMessage("""{ "jsonrpc": "2.0", "method": "notifications/cancelled", "params": {} }"""));
    }

    [Fact]
    public async Task Server_loop_answers_line_by_line_until_input_ends()
    {
        string input = string.Join("\n",
            """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}""",
            """{"jsonrpc":"2.0","method":"notifications/initialized"}""",
            "",
            """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""",
            """{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"generate_data","arguments":{"scheme":""" + Scheme + ""","count":2,"seed":1}}}""");
        var output = new StringWriter();

        int code = await Cli.RunAsync(["mcp"], new StringReader(input), output, new StringWriter());

        var lines = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(0, code);
        Assert.Equal([1, 2, 3], lines.Select(l => JsonDocument.Parse(l).RootElement.GetProperty("id").GetInt32()));
        Assert.Contains("item-", lines[2]);
    }
}
