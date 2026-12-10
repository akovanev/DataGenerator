namespace Akov.DataGenerator.Tool;

internal static class Reference
{
    private static readonly Lazy<string> Content = new(() =>
    {
        using var stream = typeof(Reference).Assembly.GetManifestResourceStream("llms.txt")
            ?? throw new InvalidOperationException("The embedded reference is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    });

    public static string Text => Content.Value;
}
