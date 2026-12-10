namespace Akov.DataGenerator.Schema;

/// <summary>
/// The scalar type names a JSON scheme can use.
/// </summary>
public static class ScalarTypes
{
    private static readonly Dictionary<string, Type> ByName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["string"] = typeof(string),
        ["int"] = typeof(int), ["int32"] = typeof(int), ["integer"] = typeof(int),
        ["long"] = typeof(long), ["int64"] = typeof(long),
        ["short"] = typeof(short), ["byte"] = typeof(byte),
        ["double"] = typeof(double), ["number"] = typeof(double),
        ["float"] = typeof(float), ["decimal"] = typeof(decimal),
        ["bool"] = typeof(bool), ["boolean"] = typeof(bool),
        ["guid"] = typeof(Guid), ["uuid"] = typeof(Guid),
        ["datetime"] = typeof(DateTime), ["datetimeoffset"] = typeof(DateTimeOffset),
        ["timespan"] = typeof(TimeSpan),
#if NET6_0_OR_GREATER
        ["date"] = typeof(DateOnly),
#else
        ["date"] = typeof(DateTime),
#endif
    };

    private static readonly Dictionary<Type, string> ByType = new()
    {
        [typeof(string)] = "string", [typeof(int)] = "int", [typeof(long)] = "long", [typeof(short)] = "short",
        [typeof(byte)] = "byte", [typeof(double)] = "double", [typeof(float)] = "float", [typeof(decimal)] = "decimal",
        [typeof(bool)] = "bool", [typeof(Guid)] = "guid", [typeof(DateTime)] = "datetime",
        [typeof(DateTimeOffset)] = "datetimeoffset", [typeof(TimeSpan)] = "timespan",
#if NET6_0_OR_GREATER
        [typeof(DateOnly)] = "date",
#endif
    };

    /// <summary>
    /// The canonical scalar type names.
    /// </summary>
    public static IReadOnlyCollection<string> Names => ByType.Values;

    internal static Type? Find(string name) => ByName.TryGetValue(name, out var type) ? type : null;

    internal static string? NameOf(Type type) => ByType.TryGetValue(type, out var name) ? name : null;
}
