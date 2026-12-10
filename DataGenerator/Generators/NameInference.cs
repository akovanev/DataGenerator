using Akov.DataGenerator.Core;

namespace Akov.DataGenerator.Generators;

/// <summary>
/// Picks a realistic generator for unconfigured string properties by their name.
/// </summary>
internal static class NameInference
{
    private static readonly Dictionary<string, GeneratorBase> ByName = Build();

    public static GeneratorBase? For(Property property)
        => ByName.TryGetValue(Normalize(property.Name), out var generator) ? generator : null;

    private static string Normalize(string name)
        => name.Replace("_", "").ToLowerInvariant();

    private static Dictionary<string, GeneratorBase> Build()
    {
        var map = new Dictionary<string, GeneratorBase>(StringComparer.Ordinal);

        void Add(GeneratorBase generator, params string[] names)
        {
            foreach (var name in names) map[name] = generator;
        }

        Add(new EmailGenerator(), "email", "emailaddress", "mail");
        Add(new PhoneGenerator(), "phone", "phonenumber", "mobile", "mobilephone", "telephone");
        Add(new IpGenerator(), "ip", "ipaddress");
        Add(new TemplateGenerator("[resource:Firstnames]"), "firstname", "givenname");
        Add(new TemplateGenerator("[resource:Lastnames]"), "lastname", "surname", "familyname");
        Add(new TemplateGenerator("[resource:Firstnames] [resource:Lastnames]"), "fullname");
        Add(new TemplateGenerator("[resource:Cities]"), "city", "town");
        Add(new TemplateGenerator("[resource:Countries]"), "country");
        Add(new TemplateGenerator("[resource:Companies]"), "company", "companyname", "organization", "organisation");
        Add(new TemplateGenerator("[resource:Addresses]"), "address", "streetaddress", "fulladdress");
        Add(new TemplateGenerator("[resource:Streets]"), "street", "streetname");
        return map;
    }

    private sealed class TemplateGenerator(string template) : GeneratorBase<string>
    {
        public override string CreateRandomValue(Property property, GenerationContext context)
            => context.CreateFromTemplate(template);
    }
}
