namespace Akov.DataGenerator.Tests;

public enum Level { Low, Medium, High }

public class Person
{
    public Guid Id { get; set; }
    public string FirstName { get; set; } = "";
    public string? LastName { get; set; }
    public string Email { get; set; } = "";
    public string Nickname { get; set; } = "";
    public int Age { get; set; }
    public long Code { get; set; }
    public short Small { get; set; }
    public byte Tiny { get; set; }
    public double Score { get; set; }
    public float Ratio { get; set; }
    public decimal Balance { get; set; }
    public bool Active { get; set; }
    public DateTime Created { get; set; }
    public DateTimeOffset Updated { get; set; }
    public DateOnly Birth { get; set; }
    public TimeSpan Duration { get; set; }
    public Level Level { get; set; }
    public int? Optional { get; set; }
    public string[] Tags { get; set; } = [];
    public List<Address> Addresses { get; set; } = [];
    public Address? Main { get; set; }
    public string Untouched { get; set; } = "initial";
    public string ReadOnly => "computed";
}

public class Address
{
    public string City { get; set; } = "";
    public string Street { get; set; } = "";
    public int Number { get; set; }
}

public record PositionalRecord(string Name, int Count, Level Level);

public class InitOnly
{
    public required string Name { get; init; }
    public int Number { get; init; }
    public string? Label { get; set; }
}

public class NoPublicConstructor
{
    private NoPublicConstructor() { }
    public string Name { get; set; } = "";
}

public class Employee
{
    public string Name { get; set; } = "";
    public Employee? Manager { get; set; }
    public List<Employee> Reports { get; set; } = [];
}

public class Collections
{
    public int[] Array { get; set; } = [];
    public List<string> List { get; set; } = [];
    public IEnumerable<int> Enumerable { get; set; } = [];
    public IReadOnlyList<long> ReadOnlyList { get; set; } = [];
    public HashSet<int> Set { get; set; } = [];
    public ICollection<Address> Objects { get; set; } = [];
    public List<int?> NullableItems { get; set; } = [];
}

public class WithDictionary
{
    public string Name { get; set; } = "";
    public Dictionary<string, string> Map { get; set; } = new();
}

public abstract class EntityBase
{
    public string Code { get; set; } = "";
}

public class Product : EntityBase
{
    public string Title { get; set; } = "";
}

public class Measurement
{
    public int Value { get; set; }
    public string Text { get; set; } = "";
    public string? Note { get; set; }
    public List<string> Labels { get; set; } = [];
    public object? Anything { get; set; }
}

// The same shapes, once through the source generator and once through reflection.

[Generatable]
public class GeneratedOrder
{
    public Guid Id { get; set; }
    public string Customer { get; set; } = "";
    public int Quantity { get; set; }
    public decimal? Discount { get; set; }
    public Level Level { get; set; }
    public List<GeneratedLine> Lines { get; set; } = [];
    public string[] Tags { get; set; } = [];
    public HashSet<int> Codes { get; set; } = [];
    public string Kept { get; set; } = "kept";
}

[Generatable]
public class GeneratedLine
{
    public string Sku { get; set; } = "";
    public int Amount { get; set; }
}

public class ReflectedOrder
{
    public Guid Id { get; set; }
    public string Customer { get; set; } = "";
    public int Quantity { get; set; }
    public decimal? Discount { get; set; }
    public Level Level { get; set; }
    public List<ReflectedLine> Lines { get; set; } = [];
    public string[] Tags { get; set; } = [];
    public HashSet<int> Codes { get; set; } = [];
    public string Kept { get; set; } = "kept";
}

public class ReflectedLine
{
    public string Sku { get; set; } = "";
    public int Amount { get; set; }
}

[Generatable]
public record GeneratedRecord(string Name, int Count, Level Level)
{
    public string? Extra { get; set; }
}

[Generatable]
public class GeneratedInitOnly
{
    public required string Name { get; init; }
    public int Number { get; init; }
    public string? Label { get; set; }
}

[Generatable]
public struct GeneratedPoint
{
    public int X { get; set; }
    public int Y { get; set; }
}
