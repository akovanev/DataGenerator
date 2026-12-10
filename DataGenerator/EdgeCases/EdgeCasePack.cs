namespace Akov.DataGenerator.EdgeCases;

/// <summary>
/// A named set of awkward values for a type, used to mix deliberately difficult data into the output.
/// </summary>
public sealed class EdgeCasePack
{
    private static readonly object?[] UnicodeValues =
    [
        "😀", "👨‍👩‍👧‍👦", "مرحبا بالعالم", "שלום עולם", "日本語のテキスト", "한국어", "é", "a​b", "İstanbul ıi",
        "‮abc", "﻿abc", "ＡＢＣ１２３", "Straße", "ǅ", "a\0b", "Z̧̛͓a̴̡l͜g̶o", "🏳️‍🌈", "­­", "Ω≈ç√∫˜µ≤≥÷"
    ];

    private static readonly object?[] InjectionValues =
    [
        "' OR '1'='1", "'; DROP TABLE users; --", "\" OR \"\"=\"", "1; SELECT * FROM information_schema.tables",
        "<script>alert(1)</script>", "<img src=x onerror=alert(1)>", "javascript:alert(1)", "\"><svg onload=alert(1)>",
        "../../../etc/passwd", "..\\..\\..\\windows\\win.ini", "${7*7}", "{{7*7}}", "#{7*7}", "%s%s%s%n", "$(whoami)", "`id`",
        "; ls -la", "| cat /etc/passwd", "value\r\nSet-Cookie: injected=1", "%00", "=cmd|' /C calc'!A0", "@SUM(1+1)",
        "<!--", "]]>", "*)(uid=*))(|(uid=*", "{\"$gt\":\"\"}",
        "<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]><x>&xxe;</x>"
    ];

    private static readonly object?[] WhitespaceValues =
    [
        " ", "   ", "\t", "\n", "\r\n", "  leading", "trailing  ", "  both  ", "multi\nline", "tab\tseparated",
        " ", "　", " \t\r\n ", "double  space"
    ];

    private static readonly object?[] MalformedDateValues =
    [
        "2023-02-30", "2023-13-01", "2021-02-29", "0000-00-00", "9999-99-99", "31/12/2020", "12/31/2020", "2020-1-1",
        "20200229", "2020-02-29T25:00:00", "1970-01-01T00:00:00+25:00", "2020-06-15T12:00:00Z ", "not a date", "01-02-03"
    ];

    private readonly Func<Type, IReadOnlyList<object?>> _valuesFor;

    /// <param name="name">The pack name. Fired rules are reported as <c>EdgeCase.{name}</c>.</param>
    /// <param name="valuesFor">Returns the values for a property type, or an empty list when the pack does not apply.</param>
    public EdgeCasePack(string name, Func<Type, IReadOnlyList<object?>> valuesFor)
    {
        Name = name;
        _valuesFor = valuesFor;
    }

    public string Name { get; }

    /// <summary>
    /// Returns the values of the pack for the type; empty when the pack does not apply to it.
    /// </summary>
    public IReadOnlyList<object?> GetValues(Type type)
        => _valuesFor(Nullable.GetUnderlyingType(type) ?? type);

    /// <summary>Type limits and other boundary values: zero, min/max, empty and very long strings, calendar limits.</summary>
    public static EdgeCasePack Boundaries { get; } = new(nameof(Boundaries), BoundaryValues);

    /// <summary>Strings that stress encoding and text handling: emoji, right-to-left, combining marks, zero-width characters.</summary>
    public static EdgeCasePack Unicode { get; } = new(nameof(Unicode), type => ForString(type, UnicodeValues));

    /// <summary>Strings that must be treated as data, never executed: SQL, script, path, template and command payloads.</summary>
    public static EdgeCasePack Injection { get; } = new(nameof(Injection), type => ForString(type, InjectionValues));

    /// <summary>Blank, padded and multi-line strings.</summary>
    public static EdgeCasePack Whitespace { get; } = new(nameof(Whitespace), type => ForString(type, WhitespaceValues));

    /// <summary>Strings that look like dates but are invalid or ambiguous.</summary>
    public static EdgeCasePack MalformedDates { get; } = new(nameof(MalformedDates), type => ForString(type, MalformedDateValues));

    /// <summary>
    /// All built-in packs.
    /// </summary>
    public static IReadOnlyList<EdgeCasePack> All { get; } = [Boundaries, Unicode, Injection, Whitespace, MalformedDates];

    /// <summary>
    /// Finds a built-in pack by name, ignoring case.
    /// </summary>
    public static EdgeCasePack? Find(string name)
        => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<object?> ForString(Type type, object?[] values)
        => type == typeof(string) ? values : [];

    private static IReadOnlyList<object?> BoundaryValues(Type type)
    {
        if (type == typeof(int)) return [0, -1, 1, int.MinValue, int.MaxValue];
        if (type == typeof(long)) return [0L, -1L, 1L, long.MinValue, long.MaxValue, (long)int.MaxValue + 1, (long)int.MinValue - 1];
        if (type == typeof(short)) return [(short)0, (short)-1, short.MinValue, short.MaxValue];
        if (type == typeof(byte)) return [byte.MinValue, (byte)1, byte.MaxValue];
        if (type == typeof(double)) return [0d, -1d, double.MinValue, double.MaxValue, double.Epsilon, double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        if (type == typeof(float)) return [0f, -1f, float.MinValue, float.MaxValue, float.Epsilon, float.NaN, float.PositiveInfinity, float.NegativeInfinity];
        if (type == typeof(decimal)) return [0m, -1m, decimal.MinValue, decimal.MaxValue, 0.0000000000000000000000000001m, 0.1m + 0.2m];
        if (type == typeof(string)) return ["", "x", new string('x', 255), new string('x', 256), new string('x', 4096)];
        if (type == typeof(Guid)) return [Guid.Empty, new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff")];
        if (type == typeof(TimeSpan)) return [TimeSpan.Zero, TimeSpan.MinValue, TimeSpan.MaxValue, TimeSpan.FromTicks(1), TimeSpan.FromTicks(-1)];
        if (type == typeof(DateTime))
            return
            [
                DateTime.MinValue, DateTime.MaxValue, new DateTime(1970, 1, 1), new DateTime(1900, 1, 1),
                new DateTime(2024, 2, 29), new DateTime(2038, 1, 19, 3, 14, 8), new DateTime(1999, 12, 31, 23, 59, 59)
            ];
        if (type == typeof(DateTimeOffset))
            return
            [
                DateTimeOffset.MinValue, DateTimeOffset.MaxValue, new DateTimeOffset(1970, 1, 1, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2024, 2, 29, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2038, 1, 19, 3, 14, 8, TimeSpan.Zero),
                new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.FromHours(14)), new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.FromHours(-12))
            ];
#if NET6_0_OR_GREATER
        if (type == typeof(DateOnly)) return [DateOnly.MinValue, DateOnly.MaxValue, new DateOnly(1970, 1, 1), new DateOnly(2024, 2, 29)];
#endif
        return [];
    }
}
