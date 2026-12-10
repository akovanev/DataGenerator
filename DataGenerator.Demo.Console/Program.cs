using System.Text.Encodings.Web;
using System.Text.Json;
using Akov.DataGenerator;
using Akov.DataGenerator.EdgeCases;
using Akov.DataGenerator.FluentSyntax;
using Akov.DataGenerator.Generators;
using DataGenerator.Demo.Console;

// Template files are resolved from the working directory; the demo points at the copy next to the binary.
string lastNames = Path.Combine(AppContext.BaseDirectory, "lastnames.txt");

var scheme = new DataScheme();

//StudentGroup
scheme.ForType<StudentGroup>()
    .Ignore(s => s.CourseTeachers)
    .Property(s => s.Name).Template("[resource:Nouns]").Decorate(r => Utility.CapitalizeFirstLetter(r?.ToString()))
    .Property(s => s.Students).Count(3, 5)
    .Property(s => s.ContactPhones).Count(2, 3).UseGenerator(new PhoneGenerator());

//Student
scheme.ForType<Student>()
    .Property(s => s.FirstName).Template("[resource:Firstnames:3-4]")
    .Property(s => s.LastName).Template($"[file:{lastNames}:4-6]").Nullable(0.25)
    .Property(s => s.Email).Construct((s, context) => Utility.BuildNameWithoutSpaces(s.FirstName, s.LastName) +
                                                      context.CreateFromTemplate("@[resource:Domains]"))
    .Property(s => s.BirthDay).Range(new DateTime(1965, 1, 1), new DateTime(2009, 1, 1)).Nullable(0.1)
    .Property(s => s.Year).Range(1, 5).GenerationRule("NegativeYear", 0.2, (_, context) => context.Random.Next(-5, 0))
    .Property(s => s.Courses).Count(2, 4)
    .Property(s => s.Degree).FromCollection(["Bachelor", "Master", "Doctor"])
    .Property(s => s.Note).Template($"Note: [number:100-999] [resource:Firstnames] [file:{lastNames}] [oneof:Europe,America,Africa].")
        .EdgeCases(0.3, EdgeCasePack.Unicode, EdgeCasePack.Injection);

//Contact
scheme.ForType<Contact>()
    .Property(s => s.Phone).UseGenerator(new PhoneGenerator()).PhoneMask("## ## ## ##")
    .Property(s => s.Address).Template("[resource:Addresses]")
    .Property(s => s.IpAddress).UseGenerator(new IpGenerator()).Nullable(0.5);

// The same seed always produces the same data. Without a seed a random one is chosen and exposed as generator.Seed.
int? seed = args.Length > 0 ? int.Parse(args[0]) : null;
var dataGenerator = new SimpleDataGenerator(scheme, new DataGeneratorOptions { Seed = seed });
var result = dataGenerator.GenerateWithReport<StudentGroup>();

string json = JsonSerializer.Serialize(
    result.Value,
    new JsonSerializerOptions
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    });

Console.WriteLine(json);
Console.WriteLine();
Console.WriteLine($"Seed: {dataGenerator.Seed}");
Console.WriteLine("Rules that replaced default values:");
foreach (var rule in result.FiredRules)
    Console.WriteLine($"  {rule.Path}: {rule.RuleName}");

file static class Utility
{
    public static string? CapitalizeFirstLetter(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return input;

        return char.ToUpper(input[0]) + input[1..];
    }

    public static string BuildNameWithoutSpaces(string firstName, string? lastName)
        => (firstName + lastName?.Replace(" ", "")).ToLower();
}
