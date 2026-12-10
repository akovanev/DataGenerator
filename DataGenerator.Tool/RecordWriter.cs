using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Akov.DataGenerator.Tool;

/// <summary>
/// Writes generated records as JSON, CSV or SQL.
/// </summary>
public static class RecordWriter
{
    public static readonly string[] Formats = ["json", "csv", "sql"];

    public static string Write(string format, string typeName, IReadOnlyList<Dictionary<string, object?>> records)
        => format.ToLowerInvariant() switch
        {
            "json" => ToJson(records, indented: true),
            "csv" => ToCsv(records),
            "sql" => ToSql(typeName, records),
            _ => throw new ArgumentException($"Unknown format '{format}'. Supported formats: {string.Join(", ", Formats)}.")
        };

    public static string ToJson(object? value, bool indented)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
               {
                   Indented = indented,
                   Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
               }))
        {
            WriteValue(writer, value);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case null: writer.WriteNullValue(); break;
            case string text: writer.WriteStringValue(text); break;
            case bool flag: writer.WriteBooleanValue(flag); break;
            case byte or short or int or long: writer.WriteNumberValue(Convert.ToInt64(value)); break;
            case decimal number: writer.WriteNumberValue(number); break;
            case float or double:
                double d = Convert.ToDouble(value);
                // JSON has no NaN or infinity; they are written as strings.
                if (double.IsNaN(d) || double.IsInfinity(d)) writer.WriteStringValue(d.ToString(CultureInfo.InvariantCulture));
                else writer.WriteNumberValue(d);
                break;
            case IDictionary<string, object?> record:
                writer.WriteStartObject();
                foreach (var pair in record)
                {
                    writer.WritePropertyName(pair.Key);
                    WriteValue(writer, pair.Value);
                }
                writer.WriteEndObject();
                break;
            case IEnumerable items:
                writer.WriteStartArray();
                foreach (var item in items) WriteValue(writer, item);
                writer.WriteEndArray();
                break;
            default: writer.WriteStringValue(FormatScalar(value)); break;
        }
    }

    private static string ToCsv(IReadOnlyList<Dictionary<string, object?>> records)
    {
        var columns = Columns(records);
        var builder = new StringBuilder();
        builder.AppendLine(string.Join(",", columns.Select(CsvEscape)));

        foreach (var record in records)
            builder.AppendLine(string.Join(",", columns.Select(c =>
                record.TryGetValue(c, out var value) && value is not null ? CsvEscape(FormatFlat(value)) : "")));

        return builder.ToString();
    }

    private static string ToSql(string typeName, IReadOnlyList<Dictionary<string, object?>> records)
    {
        var columns = Columns(records);
        string columnList = string.Join(", ", columns.Select(SqlIdentifier));
        var builder = new StringBuilder();

        foreach (var record in records)
        {
            var values = columns.Select(c => record.TryGetValue(c, out var value) ? SqlLiteral(value) : "NULL");
            builder.Append("INSERT INTO ").Append(SqlIdentifier(typeName)).Append(" (").Append(columnList)
                .Append(") VALUES (").Append(string.Join(", ", values)).AppendLine(");");
        }

        return builder.ToString();
    }

    private static List<string> Columns(IReadOnlyList<Dictionary<string, object?>> records)
    {
        var columns = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in records)
            foreach (var key in record.Keys)
                if (seen.Add(key))
                    columns.Add(key);
        return columns;
    }

    private static string FormatFlat(object value)
        => value switch
        {
            string text => text,
            bool flag => flag ? "true" : "false",
            IDictionary<string, object?> or (IEnumerable and not string) => ToJson(value, indented: false),
            _ => FormatScalar(value)
        };

    private static string FormatScalar(object value)
        => value switch
        {
            DateTime dateTime => dateTime.ToString(dateTime.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-ddTHH:mm:ss.fff", CultureInfo.InvariantCulture),
            DateTimeOffset offset => offset.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture),
            DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TimeSpan time => time.ToString("c", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };

    private static string CsvEscape(string value)
        => value.IndexOfAny([',', '"', '\n', '\r']) >= 0 || value != value.Trim()
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;

    private static string SqlIdentifier(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    private static string SqlLiteral(object? value)
        => value switch
        {
            null => "NULL",
            bool flag => flag ? "TRUE" : "FALSE",
            byte or short or int or long or decimal => FormatScalar(value),
            float or double when !double.IsNaN(Convert.ToDouble(value)) && !double.IsInfinity(Convert.ToDouble(value)) => FormatScalar(value),
            _ => "'" + FormatFlat(value).Replace("'", "''") + "'"
        };
}
