using Akov.DataGenerator.Ai;
using Akov.DataGenerator.FluentSyntax;
using Microsoft.Extensions.AI;

namespace Akov.DataGenerator.Tests;

public sealed class LlmValueProviderTests : IDisposable
{
    private readonly string _cache = Path.Combine(Path.GetTempPath(), $"datagen-pools-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_cache)) Directory.Delete(_cache, recursive: true);
    }

    private LlmValueProviderOptions Options(int size = 5) => new() { CacheDirectory = _cache, PoolSize = size };

    private static SimpleDataGenerator Generator(LlmValueProvider provider, string template, int seed = 1)
    {
        var scheme = new DataScheme();
        scheme.ForType<Address>().Property(a => a.Street).Template(template);
        var options = new DataGeneratorOptions { Seed = seed };
        options.TemplateProviders.Add(provider);
        return new SimpleDataGenerator(scheme, options);
    }

    [Fact]
    public void Model_is_asked_once_and_values_are_sampled_from_the_pool()
    {
        var client = new FakeChatClient("""["Novo Byg", "Hansen & Søn", "Nordlys ApS"]""");
        var generator = Generator(new LlmValueProvider(client, Options()), "[llm:Danish company names]");

        var values = generator.GenerateForType<Address>(100).Select(a => a.Street).Distinct().OrderBy(v => v, StringComparer.Ordinal);

        Assert.Equal(["Hansen & Søn", "Nordlys ApS", "Novo Byg"], values);
        Assert.Equal(1, client.Calls);
        Assert.Contains("Danish company names", client.LastPrompt);
        Assert.Contains("5", client.LastPrompt);
    }

    [Fact]
    public void Pool_is_cached_on_disk_and_reused_without_a_model()
    {
        var client = new FakeChatClient("""["one", "two", "three"]""");
        var online = new LlmValueProvider(client, Options());
        var first = Generator(online, "[llm:words]", seed: 9).GenerateForType<Address>(30).Select(a => a.Street).ToList();

        string path = online.GetCachePath("words");
        Assert.True(File.Exists(path));
        Assert.StartsWith("words-", Path.GetFileName(path));
        Assert.Contains("\"three\"", File.ReadAllText(path));

        var offline = new LlmValueProvider(null, Options());
        var second = Generator(offline, "[llm:words]", seed: 9).GenerateForType<Address>(30).Select(a => a.Street).ToList();

        Assert.Equal(first, second);
        Assert.Equal(1, client.Calls);
    }

    [Fact]
    public void Cache_only_mode_fails_clearly_for_a_missing_pool()
    {
        var generator = Generator(new LlmValueProvider(null, Options()), "[llm:not cached]");

        var error = Assert.Throws<InvalidOperationException>(() => generator.GenerateForType<Address>());
        Assert.Contains("[llm:not cached]", error.Message);
        Assert.Contains("no chat client", error.Message);
    }

    [Fact]
    public void Pool_size_and_prompt_are_part_of_the_cache_key()
    {
        var provider = new LlmValueProvider(null, Options(5));

        Assert.NotEqual(provider.GetCachePath("a"), provider.GetCachePath("b"));
        Assert.NotEqual(provider.GetCachePath("a"), new LlmValueProvider(null, Options(6)).GetCachePath("a"));
        Assert.Equal(provider.GetCachePath("a"), new LlmValueProvider(null, Options(5)).GetCachePath("a"));
        Assert.DoesNotContain("..", Path.GetFileName(provider.GetCachePath("../../etc/passwd")));
        Assert.Equal(_cache, Path.GetDirectoryName(provider.GetCachePath("../../etc/passwd")));
    }

    [Fact]
    public void Length_filter_applies_to_llm_pools()
    {
        var client = new FakeChatClient("""["ab", "abcd", "abcdefgh"]""");
        var generator = Generator(new LlmValueProvider(client, Options()), "[llm:words:3-5]");

        Assert.All(generator.GenerateForType<Address>(20), a => Assert.Equal("abcd", a.Street));
    }

    [Fact]
    public async Task Prefetch_fills_pools_ahead_of_generation()
    {
        var client = new FakeChatClient("""["x"]""");
        var provider = new LlmValueProvider(client, Options());

        await provider.PrefetchAsync(["first", "second", "first"]);

        Assert.Equal(2, client.Calls);
        Assert.Equal(["x"], provider.GetValues("first"));
        Assert.Equal(2, client.Calls);
    }

    [Fact]
    public async Task Model_id_is_passed_to_the_client()
    {
        var client = new FakeChatClient("""["x"]""");
        var options = Options();
        options.ModelId = "some-model";

        await new LlmValueProvider(client, options).GetValuesAsync("anything");

        Assert.Equal("some-model", client.LastOptions?.ModelId);
    }

    [Theory]
    [InlineData("""["a", "b"]""", new[] { "a", "b" })]
    [InlineData("Here you go:\n```json\n[\"a\", \"b\"]\n```\nEnjoy!", new[] { "a", "b" })]
    [InlineData("""[" a ", "a", "", 5, null, "b"]""", new[] { "a", "b" })]
    [InlineData("no array here", new string[0])]
    [InlineData("[broken", new string[0])]
    [InlineData("", new string[0])]
    public void Model_responses_are_parsed_tolerantly(string response, string[] expected)
        => Assert.Equal(expected, LlmValueProvider.ParseValues(response));

    [Fact]
    public async Task Unusable_model_response_fails_and_is_not_cached()
    {
        var provider = new LlmValueProvider(new FakeChatClient("I cannot do that."), Options());

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.GetValuesAsync("words"));
        Assert.False(File.Exists(provider.GetCachePath("words")));
    }

    [Fact]
    public void Invalid_pool_size_is_rejected()
        => Assert.Throws<ArgumentException>(() => new LlmValueProvider(null, new LlmValueProviderOptions { PoolSize = 0 }));

    private sealed class FakeChatClient(string response) : IChatClient
    {
        public int Calls { get; private set; }
        public string LastPrompt { get; private set; } = "";
        public ChatOptions? LastOptions { get; private set; }

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastPrompt = string.Join("\n", messages.Select(m => m.Text));
            LastOptions = options;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, response)));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
