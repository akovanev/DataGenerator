using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Akov.DataGenerator.Templates;
using Microsoft.Extensions.AI;

namespace Akov.DataGenerator.Ai;

/// <summary>
/// The settings of <see cref="LlmValueProvider"/>.
/// </summary>
public sealed class LlmValueProviderOptions
{
    /// <summary>
    /// Where the pools are stored. Commit this directory to make runs reproducible and offline for everyone.
    /// </summary>
    public string CacheDirectory { get; set; } = Path.Combine(".datagen", "pools");

    /// <summary>
    /// How many values to ask the model for.
    /// </summary>
    public int PoolSize { get; set; } = 50;

    /// <summary>
    /// The model to request, when the chat client serves more than one.
    /// </summary>
    public string? ModelId { get; set; }
}

/// <summary>
/// Serves <c>[llm:prompt]</c> template placeholders, for example <c>[llm:Danish company names]</c>.
/// The model is asked once per prompt for a list of values; the list is cached on disk and then sampled
/// with the generator's seeded random. The model is never called per generated value.
/// </summary>
/// <remarks>
/// Without a chat client the provider works in cache-only mode: a prompt that is not cached yet fails with
/// a clear error instead of calling a model. This is the recommended mode for CI.
/// </remarks>
public sealed class LlmValueProvider : ITemplateValueProvider
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly IChatClient? _chatClient;
    private readonly LlmValueProviderOptions _options;
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _pools = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <param name="chatClient">The chat client that fills missing pools; null for cache-only mode.</param>
    /// <param name="options">The provider settings.</param>
    public LlmValueProvider(IChatClient? chatClient, LlmValueProviderOptions? options = null)
    {
        _chatClient = chatClient;
        _options = options ?? new LlmValueProviderOptions();
        if (_options.PoolSize <= 0)
            throw new ArgumentException("PoolSize must be positive.", nameof(options));
    }

    /// <inheritdoc />
    public string Name => "llm";

    /// <summary>
    /// Returns the pool for the prompt: from memory, from the disk cache, or from the model.
    /// Call <see cref="PrefetchAsync"/> first to keep model calls out of the synchronous generation path.
    /// </summary>
    public IReadOnlyList<string> GetValues(string argument)
        => _pools.TryGetValue(argument, out var values)
            ? values
            : Task.Run(() => GetValuesAsync(argument)).GetAwaiter().GetResult();

    /// <summary>
    /// Makes sure the pools for the prompts are available, asking the model for the ones that are not cached.
    /// </summary>
    public async Task PrefetchAsync(IEnumerable<string> prompts, CancellationToken cancellationToken = default)
    {
        foreach (var prompt in prompts)
            await GetValuesAsync(prompt, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns the pool for the prompt: from memory, from the disk cache, or from the model.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetValuesAsync(string prompt, CancellationToken cancellationToken = default)
    {
        if (_pools.TryGetValue(prompt, out var values)) return values;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_pools.TryGetValue(prompt, out values)) return values;

            string path = GetCachePath(prompt);
            values = ReadCache(path, prompt);

            if (values is null)
            {
                if (_chatClient is null)
                    throw new InvalidOperationException(
                        $"The value pool for [llm:{prompt}] is not cached at '{path}' and no chat client is configured. " +
                        "Run once with a chat client to create the pool, then commit the cache directory.");

                values = await RequestAsync(prompt, cancellationToken).ConfigureAwait(false);
                WriteCache(path, prompt, values);
            }

            _pools[prompt] = values;
            return values;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The cache file of a prompt: a readable slug plus a hash of the prompt and the pool size.
    /// </summary>
    public string GetCachePath(string prompt)
    {
        var slug = new StringBuilder();
        foreach (char c in prompt.ToLowerInvariant())
        {
            if (slug.Length >= 40) break;
            if (char.IsAsciiLetterOrDigit(c)) slug.Append(c);
            else if (slug.Length > 0 && slug[^1] != '-') slug.Append('-');
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{prompt}|{_options.PoolSize}"));
        string name = $"{slug.ToString().Trim('-')}-{Convert.ToHexString(hash, 0, 6).ToLowerInvariant()}.json";
        return Path.Combine(_options.CacheDirectory, name);
    }

    private async Task<IReadOnlyList<string>> RequestAsync(string prompt, CancellationToken cancellationToken)
    {
        string request =
            $"Generate {_options.PoolSize} distinct, realistic values for test data matching this description: \"{prompt}\".\n" +
            "Respond with a JSON array of strings only. No explanations, no markdown, no numbering.";

        var chatOptions = _options.ModelId is null ? null : new ChatOptions { ModelId = _options.ModelId };
        var response = await _chatClient!.GetResponseAsync(request, chatOptions, cancellationToken).ConfigureAwait(false);

        var values = ParseValues(response.Text);
        if (values.Count == 0)
            throw new InvalidOperationException($"The model returned no usable values for [llm:{prompt}]. Response: {Truncate(response.Text)}");

        return values;
    }

    /// <summary>
    /// Extracts the string array from a model response, tolerating text or code fences around it.
    /// The values are data: they are trimmed and de-duplicated, never interpreted.
    /// </summary>
    internal static IReadOnlyList<string> ParseValues(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];

        int start = text.IndexOf('[');
        int end = text.LastIndexOf(']');
        if (start < 0 || end <= start) return [];

        try
        {
            using var document = JsonDocument.Parse(text.AsMemory(start, end - start + 1));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var values = new List<string>();
            foreach (var item in document.RootElement.EnumerateArray())
            {
                string? value = item.ValueKind == JsonValueKind.String ? item.GetString()?.Trim() : null;
                if (!string.IsNullOrEmpty(value) && seen.Add(value)) values.Add(value);
            }

            return values;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static IReadOnlyList<string>? ReadCache(string path, string prompt)
    {
        if (!File.Exists(path)) return null;

        try
        {
            var pool = JsonSerializer.Deserialize<CachedPool>(File.ReadAllText(path), JsonOptions);
            return pool?.Values is { Length: > 0 } && pool.Prompt == prompt ? pool.Values : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void WriteCache(string path, string prompt, IReadOnlyList<string> values)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var pool = new CachedPool { Prompt = prompt, PoolSize = _options.PoolSize, Values = values.ToArray() };
        File.WriteAllText(path, JsonSerializer.Serialize(pool, JsonOptions));
    }

    private static string Truncate(string? text)
        => text is null ? "" : text.Length <= 200 ? text : text[..200] + "...";

    private sealed class CachedPool
    {
        public string Prompt { get; set; } = "";
        public int PoolSize { get; set; }
        public string[] Values { get; set; } = [];
    }
}
