namespace Akov.DataGenerator;

/// <summary>
/// Marks a type for the DataGenerator source generator, which emits a reflection-free accessor for it.
/// Types without the attribute still work through a cached reflection-based accessor.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class GeneratableAttribute : Attribute;
