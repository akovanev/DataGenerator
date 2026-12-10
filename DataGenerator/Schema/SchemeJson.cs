using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Akov.DataGenerator.Schema;

/// <summary>
/// Reads and writes the JSON scheme format without reflection.
/// </summary>
internal static class SchemeJson
{
    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    private static readonly string[] PropertyFields =
    [
        "type", "ignore", "min", "max", "minCount", "maxCount", "minDate", "maxDate", "minLength", "maxLength",
        "phoneMask", "template", "oneOf", "generator", "nullable", "edgeCases", "rules"
    ];

    public static Dictionary<string, TypeDefinition> Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, ReadOptions);
        }
        catch (JsonException e)
        {
            throw new FormatException($"The scheme is not valid JSON: {e.Message}", e);
        }

        using (document)
        {
            var root = document.RootElement;
            Expect(root, JsonValueKind.Object, "The scheme");

            if (!TryGet(root, "types", out var types))
                throw new FormatException("The scheme must have a \"types\" object.");
            Expect(types, JsonValueKind.Object, "\"types\"");

            foreach (var member in root.EnumerateObject())
                if (!IsOneOf(member.Name, "types", "$schema", "description"))
                    throw new FormatException($"Unknown scheme field \"{member.Name}\". Expected: types, description.");

            var result = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
            foreach (var type in types.EnumerateObject())
            {
                Expect(type.Value, JsonValueKind.Object, $"Type \"{type.Name}\"");
                if (!TryGet(type.Value, "properties", out var properties))
                    throw new FormatException($"Type \"{type.Name}\" must have a \"properties\" object.");
                Expect(properties, JsonValueKind.Object, $"\"properties\" of type \"{type.Name}\"");

                foreach (var member in type.Value.EnumerateObject())
                    if (!IsOneOf(member.Name, "properties", "description"))
                        throw new FormatException($"Unknown field \"{member.Name}\" in type \"{type.Name}\". Expected: properties, description.");

                var definition = new TypeDefinition();
                foreach (var property in properties.EnumerateObject())
                    definition.Properties[property.Name] = ParseProperty(property.Value, $"{type.Name}.{property.Name}");
                result[type.Name] = definition;
            }

            return result;
        }
    }

    private static PropertyDefinition ParseProperty(JsonElement element, string path)
    {
        // Shorthand: "Name": "string" is the same as "Name": { "type": "string" }.
        if (element.ValueKind == JsonValueKind.String)
            return new PropertyDefinition { Type = element.GetString() };

        Expect(element, JsonValueKind.Object, $"Property \"{path}\"");
        var definition = new PropertyDefinition();

        foreach (var member in element.EnumerateObject())
        {
            string field = PropertyFields.FirstOrDefault(f => string.Equals(f, member.Name, StringComparison.OrdinalIgnoreCase))
                ?? throw new FormatException(
                    $"Unknown field \"{member.Name}\" in property \"{path}\". Expected one of: {string.Join(", ", PropertyFields)}.");
            var value = member.Value;
            string where = $"\"{field}\" of property \"{path}\"";

            try
            {
                switch (field)
                {
                    case "type": definition.Type = value.GetString(); break;
                    case "ignore": definition.Ignore = value.GetBoolean(); break;
                    case "min": definition.Min = value.GetDouble(); break;
                    case "max": definition.Max = value.GetDouble(); break;
                    case "minCount": definition.MinCount = value.GetInt32(); break;
                    case "maxCount": definition.MaxCount = value.GetInt32(); break;
                    case "minDate": definition.MinDate = ParseDate(value); break;
                    case "maxDate": definition.MaxDate = ParseDate(value); break;
                    case "minLength": definition.MinLength = value.GetInt32(); break;
                    case "maxLength": definition.MaxLength = value.GetInt32(); break;
                    case "phoneMask": definition.PhoneMask = value.GetString(); break;
                    case "template": definition.Template = value.GetString(); break;
                    case "generator": definition.Generator = value.GetString(); break;
                    case "nullable": definition.Nullable = value.GetDouble(); break;
                    case "oneOf":
                        Expect(value, JsonValueKind.Array, where);
                        definition.OneOf = value.EnumerateArray().Select(v => ParseScalar(v, where)).ToList();
                        break;
                    case "rules":
                        Expect(value, JsonValueKind.Object, where);
                        definition.Rules = new Dictionary<string, object?>(StringComparer.Ordinal);
                        foreach (var rule in value.EnumerateObject())
                            definition.Rules[rule.Name] = ParseScalar(rule.Value, where);
                        break;
                    case "edgeCases":
                        definition.EdgeCases = ParseEdgeCases(value, where);
                        break;
                }
            }
            catch (Exception e) when (e is InvalidOperationException or FormatException { InnerException: null } && !e.Message.Contains(where))
            {
                throw new FormatException($"Invalid value for {where}: {e.Message}", e);
            }
        }

        return definition;
    }

    private static EdgeCasesDefinition ParseEdgeCases(JsonElement value, string where)
    {
        // Shorthand: "edgeCases": 0.1 uses every pack that applies to the type.
        if (value.ValueKind == JsonValueKind.Number)
            return new EdgeCasesDefinition { Probability = value.GetDouble() };

        Expect(value, JsonValueKind.Object, where);
        var definition = new EdgeCasesDefinition();
        bool hasProbability = false;

        foreach (var member in value.EnumerateObject())
        {
            if (string.Equals(member.Name, "probability", StringComparison.OrdinalIgnoreCase))
            {
                definition.Probability = member.Value.GetDouble();
                hasProbability = true;
            }
            else if (string.Equals(member.Name, "packs", StringComparison.OrdinalIgnoreCase))
            {
                Expect(member.Value, JsonValueKind.Array, $"\"packs\" in {where}");
                foreach (var pack in member.Value.EnumerateArray())
                    definition.Packs.Add(pack.GetString() ?? throw new FormatException($"A pack name in {where} is null."));
            }
            else
            {
                throw new FormatException($"Unknown field \"{member.Name}\" in {where}. Expected: probability, packs.");
            }
        }

        if (!hasProbability)
            throw new FormatException($"{where} must have a \"probability\".");

        return definition;
    }

    private static object? ParseScalar(JsonElement value, string where)
        => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.TryGetInt64(out long integer) ? integer : value.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            _ => throw new FormatException($"Values in {where} must be strings, numbers, booleans or null.")
        };

    private static DateTime ParseDate(JsonElement value)
        => DateTime.SpecifyKind(
            DateTime.Parse(
                value.GetString() ?? throw new FormatException("A date must be an ISO 8601 string."),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
            DateTimeKind.Unspecified);

    public static string Write(IEnumerable<KeyValuePair<string, TypeDefinition>> types)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
               {
                   Indented = true,
                   Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
               }))
        {
            writer.WriteStartObject();
            writer.WriteStartObject("types");
            foreach (var type in types)
            {
                writer.WriteStartObject(type.Key);
                writer.WriteStartObject("properties");
                foreach (var property in type.Value.Properties)
                {
                    writer.WritePropertyName(property.Key);
                    WriteProperty(writer, property.Value);
                }
                writer.WriteEndObject();
                writer.WriteEndObject();
            }
            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteProperty(Utf8JsonWriter writer, PropertyDefinition definition)
    {
        writer.WriteStartObject();
        if (definition.Type is not null) writer.WriteString("type", definition.Type);
        if (definition.Ignore) writer.WriteBoolean("ignore", true);
        if (definition.Min is not null) WriteNumber(writer, "min", definition.Min.Value);
        if (definition.Max is not null) WriteNumber(writer, "max", definition.Max.Value);
        if (definition.MinCount is not null) writer.WriteNumber("minCount", definition.MinCount.Value);
        if (definition.MaxCount is not null) writer.WriteNumber("maxCount", definition.MaxCount.Value);
        if (definition.MinDate is not null) writer.WriteString("minDate", FormatDate(definition.MinDate.Value));
        if (definition.MaxDate is not null) writer.WriteString("maxDate", FormatDate(definition.MaxDate.Value));
        if (definition.MinLength is not null) writer.WriteNumber("minLength", definition.MinLength.Value);
        if (definition.MaxLength is not null) writer.WriteNumber("maxLength", definition.MaxLength.Value);
        if (definition.PhoneMask is not null) writer.WriteString("phoneMask", definition.PhoneMask);
        if (definition.Template is not null) writer.WriteString("template", definition.Template);
        if (definition.Generator is not null) writer.WriteString("generator", definition.Generator);

        if (definition.OneOf is not null)
        {
            writer.WriteStartArray("oneOf");
            foreach (var value in definition.OneOf) WriteScalar(writer, value);
            writer.WriteEndArray();
        }

        if (definition.Nullable is not null) WriteNumber(writer, "nullable", definition.Nullable.Value);

        if (definition.EdgeCases is not null)
        {
            writer.WriteStartObject("edgeCases");
            WriteNumber(writer, "probability", definition.EdgeCases.Probability);
            writer.WriteStartArray("packs");
            foreach (var pack in definition.EdgeCases.Packs) writer.WriteStringValue(pack);
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        if (definition.Rules is not null)
        {
            writer.WriteStartObject("rules");
            foreach (var rule in definition.Rules)
            {
                writer.WritePropertyName(rule.Key);
                WriteScalar(writer, rule.Value);
            }
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static void WriteScalar(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null: writer.WriteNullValue(); break;
            case string text: writer.WriteStringValue(text); break;
            case bool flag: writer.WriteBooleanValue(flag); break;
            case long integer: writer.WriteNumberValue(integer); break;
            case double number: WriteNumberValue(writer, number); break;
            default: writer.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture)); break;
        }
    }

    private static void WriteNumber(Utf8JsonWriter writer, string name, double value)
    {
        writer.WritePropertyName(name);
        WriteNumberValue(writer, value);
    }

    private static void WriteNumberValue(Utf8JsonWriter writer, double value)
    {
        if (Math.Abs(value) < 1e15 && Math.Floor(value) == value) writer.WriteNumberValue((long)value);
        else writer.WriteNumberValue(value);
    }

    private static string FormatDate(DateTime value)
        => value.TimeOfDay == TimeSpan.Zero
            ? value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : value.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture);

    private static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        foreach (var member in element.EnumerateObject())
        {
            if (string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = member.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static bool IsOneOf(string name, params string[] names)
        => names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

    private static void Expect(JsonElement element, JsonValueKind kind, string what)
    {
        if (element.ValueKind != kind)
            throw new FormatException($"{what} must be a JSON {kind.ToString().ToLowerInvariant()}, but it is {element.ValueKind.ToString().ToLowerInvariant()}.");
    }
}
