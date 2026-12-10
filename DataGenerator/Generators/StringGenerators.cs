using System.Text;
using Akov.DataGenerator.Core;
using Akov.DataGenerator.Core.Constants;

namespace Akov.DataGenerator.Generators;

public class StringGenerator : GeneratorBase<string>
{
    public override string CreateRandomValue(Property property, GenerationContext context)
    {
        var template = property.GetValueRule(ValueRules.Template);
        if (template is not null)
            return context.CreateFromTemplate(template.ToString()!);

        var minLength = property.GetValueRule(ValueRules.MinLength) ?? DefaultValues.Values[ValueRules.MinLength];
        var maxLength = property.GetValueRule(ValueRules.MaxLength) ?? DefaultValues.Values[ValueRules.MaxLength];

        return GenerateRandomString(context.Random, GetChars(), Convert.ToInt32(minLength), Convert.ToInt32(maxLength));
    }

    // ReSharper disable once VirtualMemberNeverOverridden.Global
    protected virtual string GetChars()
        => "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    // ReSharper disable once MemberCanBePrivate.Global
    protected static string GenerateRandomString(Random random, string chars, int minLength, int maxLength)
    {
        int length = random.Next(minLength, maxLength + 1); // Random length between min and max
        char[] stringChars = new char[length];

        for (int i = 0; i < length; i++)
        {
            stringChars[i] = chars[random.Next(chars.Length)];
        }

        return new string(stringChars);
    }
}

public class EmailGenerator : GeneratorBase<string>
{
    public override string CreateRandomValue(Property property, GenerationContext context)
    {
        // The random calls are made in a fixed order so that seeded output stays stable.
        string first = ToLocalPart(context.CreateFromTemplate("[resource:Firstnames]"));
        string last = ToLocalPart(context.CreateFromTemplate("[resource:Lastnames]"));
        char delimiter = context.Random.Next(0, 2) == 1 ? '.' : '-';
        string domain = context.CreateFromTemplate("[resource:Domains]");
        return $"{first}{delimiter}{last}@{domain}";
    }

    /// <summary>
    /// Turns a name into a plain lowercase email part: "O'Brien" becomes "obrien", "José" becomes "jose".
    /// </summary>
    protected static string ToLocalPart(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (char c in name.Normalize(NormalizationForm.FormD))
        {
            if (c < 128 && char.IsLetterOrDigit(c)) builder.Append(char.ToLowerInvariant(c));
        }
        return builder.ToString();
    }
}

public class PhoneGenerator : GeneratorBase<string>
{
    private const char SpecialSymbol = '#';

    public override string CreateRandomValue(Property property, GenerationContext context)
    {
        var mask = property.GetValueRule(ValueRules.PhoneMask) ?? DefaultValues.Values[ValueRules.PhoneMask];

        var builder = new StringBuilder();
        foreach (var c in mask.ToString()!)
        {
            if (c == SpecialSymbol) builder.Append((char)('0' + context.Random.Next(0, 10)));
            else builder.Append(c);
        }

        return builder.ToString();
    }
}

public class IpGenerator : GeneratorBase<string>
{
    public override string CreateRandomValue(Property property, GenerationContext context)
    {
        var random = context.Random;
        return $"{random.Next(1, 256)}.{random.Next(1, 256)}.{random.Next(1, 256)}.{random.Next(1, 256)}";
    }
}

public class SetGenerator : GeneratorBase<object>
{
    public override object? CreateRandomValue(Property property, GenerationContext context)
    {
        var value = property.GetValueRule(ValueRules.Set)
                    ?? throw new InvalidOperationException($"The array/list of values is not setup for the property {property.Name}.");

        var array = value as object?[] ?? ((System.Collections.IEnumerable)value).Cast<object?>().ToArray();
        if (array.Length == 0)
            throw new InvalidOperationException($"The array/list of values for the property {property.Name} is empty.");

        return array[context.Random.Next(array.Length)];
    }
}
