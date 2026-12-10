using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Akov.DataGenerator.Tool;

/// <summary>
/// A minimal Model Context Protocol server over stdio (newline-delimited JSON-RPC 2.0) exposing data generation as tools.
/// </summary>
public sealed class McpServer(bool allowFiles = false)
{
    public const int MaxCount = 10_000;
    private const string LatestProtocolVersion = "2025-06-18";
    private static readonly string[] SupportedProtocolVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    public async Task RunAsync(TextReader input, TextWriter output, CancellationToken cancellationToken = default)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            string? line = await input.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null) break;
            if (string.IsNullOrWhiteSpace(line)) continue;

            string? response = HandleMessage(line);
            if (response is null) continue;

            await output.WriteLineAsync(response.AsMemory(), cancellationToken).ConfigureAwait(false);
            await output.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Handles one JSON-RPC message and returns the response, or null for notifications.
    /// </summary>
    public string? HandleMessage(string message)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(message);
        }
        catch (JsonException e)
        {
            return Error(null, -32700, "Parse error: " + e.Message);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("method", out var methodElement) ||
                methodElement.ValueKind != JsonValueKind.String)
                return Error(null, -32600, "Invalid request");

            bool hasId = root.TryGetProperty("id", out var id) && id.ValueKind != JsonValueKind.Null;
            string method = methodElement.GetString()!;
            root.TryGetProperty("params", out var parameters);

            // Notifications get no response.
            if (!hasId) return null;

            try
            {
                return method switch
                {
                    "initialize" => Result(id, w => WriteInitialize(w, parameters)),
                    "ping" => Result(id, w => { w.WriteStartObject(); w.WriteEndObject(); }),
                    "tools/list" => Result(id, WriteTools),
                    "tools/call" => Result(id, w => WriteToolCall(w, parameters)),
                    _ => Error(id, -32601, $"Method not found: {method}")
                };
            }
            catch (ArgumentException e)
            {
                return Error(id, -32602, e.Message);
            }
        }
    }

    private static void WriteInitialize(Utf8JsonWriter writer, JsonElement parameters)
    {
        string? requested = parameters.ValueKind == JsonValueKind.Object &&
                            parameters.TryGetProperty("protocolVersion", out var version) && version.ValueKind == JsonValueKind.String
            ? version.GetString()
            : null;

        writer.WriteStartObject();
        writer.WriteString("protocolVersion",
            requested is not null && Array.IndexOf(SupportedProtocolVersions, requested) >= 0 ? requested : LatestProtocolVersion);
        writer.WriteStartObject("capabilities");
        writer.WriteStartObject("tools");
        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.WriteStartObject("serverInfo");
        writer.WriteString("name", "datagen");
        writer.WriteString("version", typeof(McpServer).Assembly.GetName().Version?.ToString(3) ?? "3.0.0");
        writer.WriteEndObject();
        writer.WriteString("instructions",
            "Generates deterministic test data from a JSON scheme. Call get_scheme_reference first to learn the scheme format, " +
            "validate_scheme to check a scheme, then generate_data. The same seed and scheme always produce the same data.");
        writer.WriteEndObject();
    }

    private static void WriteTools(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteStartArray("tools");

        WriteTool(writer, "generate_data",
            "Generate test data records from a JSON scheme. Deterministic: the same scheme and seed give the same records. " +
            "Returns the data in the requested format and the seed that was used.",
            w =>
            {
                WriteSchemeProperty(w);
                WriteProperty(w, "type", "string", "The scheme type to generate. Optional when the scheme defines exactly one type.");
                WriteProperty(w, "count", "integer", $"How many records to generate (default 10, max {MaxCount}).");
                WriteProperty(w, "seed", "integer", "The seed. Omit for a random seed; the seed used is returned.");
                w.WriteStartObject("format");
                w.WriteString("type", "string");
                w.WriteStartArray("enum");
                foreach (var format in RecordWriter.Formats) w.WriteStringValue(format);
                w.WriteEndArray();
                w.WriteString("description", "The output format (default json).");
                w.WriteEndObject();
                WriteProperty(w, "report", "boolean", "Also return which rules (nulls, edge cases) fired and at which path.");
            },
            "scheme");

        WriteTool(writer, "validate_scheme",
            "Check a JSON scheme by generating one record of every type. Returns the type names, or a precise error to fix.",
            WriteSchemeProperty,
            "scheme");

        WriteTool(writer, "get_scheme_reference",
            "Get the reference of the JSON scheme format: types, rules, template placeholders, generators and edge-case packs.",
            _ => { });

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteSchemeProperty(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("scheme");
        writer.WriteStartArray("type");
        writer.WriteStringValue("object");
        writer.WriteStringValue("string");
        writer.WriteEndArray();
        writer.WriteString("description", "The scheme: a JSON object, or the same as a JSON string. See get_scheme_reference.");
        writer.WriteEndObject();
    }

    private static void WriteProperty(Utf8JsonWriter writer, string name, string type, string description)
    {
        writer.WriteStartObject(name);
        writer.WriteString("type", type);
        writer.WriteString("description", description);
        writer.WriteEndObject();
    }

    private static void WriteTool(Utf8JsonWriter writer, string name, string description, Action<Utf8JsonWriter> properties, params string[] required)
    {
        writer.WriteStartObject();
        writer.WriteString("name", name);
        writer.WriteString("description", description);
        writer.WriteStartObject("inputSchema");
        writer.WriteString("type", "object");
        writer.WriteStartObject("properties");
        properties(writer);
        writer.WriteEndObject();
        if (required.Length > 0)
        {
            writer.WriteStartArray("required");
            foreach (var item in required) writer.WriteStringValue(item);
            writer.WriteEndArray();
        }
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private void WriteToolCall(Utf8JsonWriter writer, JsonElement parameters)
    {
        if (parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty("name", out var nameElement) ||
            nameElement.ValueKind != JsonValueKind.String)
            throw new ArgumentException("tools/call requires a tool name.");

        string name = nameElement.GetString()!;
        JsonElement arguments = default;
        if (parameters.TryGetProperty("arguments", out var given)) arguments = given;

        if (name is not ("generate_data" or "validate_scheme" or "get_scheme_reference"))
            throw new ArgumentException($"Unknown tool: {name}");

        var texts = new List<string>();
        bool isError = false;

        try
        {
            switch (name)
            {
                case "generate_data":
                    var result = GenerateCommand.Run(new GenerateRequest(
                        ReadScheme(arguments),
                        ReadString(arguments, "type"),
                        ReadInt(arguments, "count") ?? 10,
                        ReadInt(arguments, "seed"),
                        ReadString(arguments, "format") ?? "json",
                        AllowFiles: allowFiles,
                        Report: ReadBool(arguments, "report")).Checked());
                    texts.Add(result.Output);
                    texts.Add($"seed: {result.Seed}");
                    if (ReadBool(arguments, "report"))
                        texts.Add("fired rules: " + RecordWriter.ToJson(result.FiredRules.Select(r => new Dictionary<string, object?>
                        {
                            ["path"] = r.Path, ["rule"] = r.RuleName, ["value"] = r.Value
                        }).ToList(), indented: false));
                    break;

                case "validate_scheme":
                    var types = GenerateCommand.Validate(ReadScheme(arguments), allowFiles);
                    texts.Add($"The scheme is valid. Types: {string.Join(", ", types)}.");
                    break;

                case "get_scheme_reference":
                    texts.Add(Reference.Text);
                    break;
            }
        }
        catch (Exception e)
        {
            // Tool failures are reported as results so the model can read the message and fix its input.
            texts.Clear();
            texts.Add(e.Message);
            isError = true;
        }

        writer.WriteStartObject();
        writer.WriteStartArray("content");
        foreach (var text in texts)
        {
            writer.WriteStartObject();
            writer.WriteString("type", "text");
            writer.WriteString("text", text);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteBoolean("isError", isError);
        writer.WriteEndObject();
    }

    private static string ReadScheme(JsonElement arguments)
    {
        if (arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty("scheme", out var scheme))
        {
            if (scheme.ValueKind == JsonValueKind.Object) return scheme.GetRawText();
            if (scheme.ValueKind == JsonValueKind.String) return scheme.GetString()!;
        }

        throw new FormatException("The \"scheme\" argument is required: a JSON object or a JSON string.");
    }

    private static string? ReadString(JsonElement arguments, string name)
        => arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? ReadInt(JsonElement arguments, string name)
    {
        if (arguments.ValueKind != JsonValueKind.Object || !arguments.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)
            ? number
            : throw new FormatException($"The \"{name}\" argument must be an integer.");
    }

    private static bool ReadBool(JsonElement arguments, string name)
        => arguments.ValueKind == JsonValueKind.Object && arguments.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static string Result(JsonElement id, Action<Utf8JsonWriter> writeResult)
        => Write(writer =>
        {
            writer.WriteString("jsonrpc", "2.0");
            writer.WritePropertyName("id");
            id.WriteTo(writer);
            writer.WritePropertyName("result");
            writeResult(writer);
        });

    private static string Error(JsonElement? id, int code, string message)
        => Write(writer =>
        {
            writer.WriteString("jsonrpc", "2.0");
            writer.WritePropertyName("id");
            if (id is { } value) value.WriteTo(writer);
            else writer.WriteNullValue();
            writer.WriteStartObject("error");
            writer.WriteNumber("code", code);
            writer.WriteString("message", message);
            writer.WriteEndObject();
        });

    private static string Write(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        // The default encoder escapes non-ASCII characters, which keeps every message on one line.
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.Default }))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

internal static class GenerateRequestExtensions
{
    public static GenerateRequest Checked(this GenerateRequest request)
        => request.Count > McpServer.MaxCount
            ? throw new FormatException($"count must not exceed {McpServer.MaxCount} over MCP. Use the datagen command line for larger sets.")
            : request;
}
