using System.Text.Json;
using Akov.DataGenerator.Core;
using Akov.DataGenerator.Generators;

namespace Akov.DataGenerator.Tests;

internal static class TestHelpers
{
    private static readonly JsonSerializerOptions Options = new() { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

    public static string Json(object? value) => JsonSerializer.Serialize(value, Options);
}

internal sealed class ConstantGenerator(string value) : GeneratorBase<string>
{
    public override string CreateRandomValue(Property property, GenerationContext context) => value;
}
