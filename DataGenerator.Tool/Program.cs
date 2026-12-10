using System.Text;
using Akov.DataGenerator.Tool;

return await Cli.RunAsync(args, Console.In, Console.Out, Console.Error);

namespace Akov.DataGenerator.Tool
{
    public static class Cli
    {
        private const string Usage = """
            datagen - deterministic test data from a JSON scheme

            Usage:
              datagen generate --scheme <file|-> [--type <name>] [--count <n>] [--seed <n>]
                               [--format json|csv|sql] [--output <file>] [--report <file>]
              datagen validate --scheme <file|->
              datagen reference
              datagen mcp [--allow-files]

            Commands:
              generate   Generate records. The same scheme and seed always give the same output.
                         The seed used is printed to stderr. "-" reads the scheme from stdin.
              validate   Check a scheme by generating one record of every type.
              reference  Print the scheme format reference (also suitable as context for an AI agent).
              mcp        Run as a Model Context Protocol server over stdio.
                         [file:...] template placeholders are disabled unless --allow-files is given.
            """;

        public static async Task<int> RunAsync(string[] args, TextReader input, TextWriter output, TextWriter error)
        {
            if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
            {
                await output.WriteLineAsync(Usage);
                return args.Length == 0 ? 1 : 0;
            }

            try
            {
                var options = ParseOptions(args.Skip(1).ToArray());

                switch (args[0])
                {
                    case "generate":
                    {
                        string scheme = await ReadSchemeAsync(options, input);
                        var result = GenerateCommand.Run(new GenerateRequest(
                            scheme,
                            options.GetValueOrDefault("type"),
                            ParseInt(options, "count") ?? 10,
                            ParseInt(options, "seed"),
                            options.GetValueOrDefault("format") ?? "json",
                            AllowFiles: true,
                            Report: options.ContainsKey("report")));

                        if (options.TryGetValue("output", out var outputPath) && outputPath is not null)
                            await File.WriteAllTextAsync(outputPath, result.Output, new UTF8Encoding(false));
                        else
                            await output.WriteAsync(result.Output.EndsWith('\n') ? result.Output : result.Output + Environment.NewLine);

                        if (options.TryGetValue("report", out var reportPath) && reportPath is not null)
                            await File.WriteAllTextAsync(reportPath, RecordWriter.ToJson(result.FiredRules.Select(r =>
                                new Dictionary<string, object?> { ["path"] = r.Path, ["rule"] = r.RuleName, ["value"] = r.Value }).ToList(), indented: true));

                        await error.WriteLineAsync($"seed: {result.Seed}");
                        return 0;
                    }

                    case "validate":
                    {
                        var types = GenerateCommand.Validate(await ReadSchemeAsync(options, input), allowFiles: true);
                        await output.WriteLineAsync($"The scheme is valid. Types: {string.Join(", ", types)}.");
                        return 0;
                    }

                    case "reference":
                        await output.WriteLineAsync(Reference.Text);
                        return 0;

                    case "mcp":
                        await new McpServer(options.ContainsKey("allow-files")).RunAsync(input, output);
                        return 0;

                    default:
                        await error.WriteLineAsync($"Unknown command '{args[0]}'.");
                        await error.WriteLineAsync(Usage);
                        return 1;
                }
            }
            catch (Exception e) when (e is ArgumentException or FormatException or InvalidOperationException or NotSupportedException or IOException)
            {
                await error.WriteLineAsync("error: " + e.Message);
                return 1;
            }
        }

        private static readonly HashSet<string> Flags = ["allow-files"];
        private static readonly HashSet<string> ValueOptions = ["scheme", "type", "count", "seed", "format", "output", "report"];

        private static Dictionary<string, string?> ParseOptions(string[] args)
        {
            var options = new Dictionary<string, string?>(StringComparer.Ordinal);
            for (int i = 0; i < args.Length; i++)
            {
                if (!args[i].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException($"Unexpected argument '{args[i]}'.");

                string name = args[i][2..];
                if (Flags.Contains(name))
                {
                    options[name] = null;
                }
                else if (ValueOptions.Contains(name))
                {
                    if (i + 1 >= args.Length) throw new ArgumentException($"Option --{name} requires a value.");
                    options[name] = args[++i];
                }
                else
                {
                    throw new ArgumentException($"Unknown option --{name}.");
                }
            }

            return options;
        }

        private static int? ParseInt(Dictionary<string, string?> options, string name)
        {
            if (!options.TryGetValue(name, out var text)) return null;
            return int.TryParse(text, out int value) ? value : throw new ArgumentException($"Option --{name} must be an integer.");
        }

        private static async Task<string> ReadSchemeAsync(Dictionary<string, string?> options, TextReader input)
        {
            if (!options.TryGetValue("scheme", out var path) || path is null)
                throw new ArgumentException("Option --scheme is required.");

            return path == "-" ? await input.ReadToEndAsync() : await File.ReadAllTextAsync(path);
        }
    }
}
