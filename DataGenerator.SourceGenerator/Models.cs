using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Akov.DataGenerator.SourceGenerator;

// The models are value-equatable so that the incremental pipeline can cache its output.

internal sealed record TypeModel(
    string TypeName,
    string DisplayName,
    LocationInfo? Location,
    string? Error,
    EquatableArray<PropertyModel> Properties = default,
    EquatableArray<string> ParameterTypes = default);

internal sealed record PropertyModel(
    string Name,
    string TypeName,
    bool IsNullable,
    int ParameterIndex,
    bool InInitializer,
    bool Settable,
    string? ElementType,
    string? CollectionHelper)
{
    public PropertyModel AsInitializer() => this with { InInitializer = true, Settable = false };
}

internal sealed record LocationInfo(string FilePath, TextSpan TextSpan, LinePositionSpan LineSpan)
{
    public Location ToLocation() => Location.Create(FilePath, TextSpan, LineSpan);

    public static LocationInfo? From(Location? location)
        => location?.SourceTree is null
            ? null
            : new LocationInfo(location.SourceTree.FilePath, location.SourceSpan, location.GetLineSpan().Span);
}

internal readonly struct EquatableArray<T>(T[] items) : IEquatable<EquatableArray<T>>
{
    private readonly T[]? _items = items;

    public T[] Items => _items ?? Array.Empty<T>();

    public bool Equals(EquatableArray<T> other) => Items.SequenceEqual(other.Items);

    public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = 17;
            foreach (var item in Items) hash = hash * 31 + (item?.GetHashCode() ?? 0);
            return hash;
        }
    }
}
