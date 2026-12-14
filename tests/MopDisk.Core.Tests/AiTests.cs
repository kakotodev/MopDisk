using System.Net;
using System.Text;
using MopDisk.Core.Ai;
using MopDisk.Core.Insights;
using static MopDisk.Core.Tests.TestTree;

namespace MopDisk.Core.Tests;

public class AiTests
{
    [Theory]
    [InlineData(@"C:\Users\Lam\AppData\Local", @"C:\Users\<utilisateur>\AppData\Local")]
    [InlineData(@"C:\users\Lam", @"C:\users\<utilisateur>")]
    [InlineData(@"C:\Users\Public\Videos", @"C:\Users\Public\Videos")]
    [InlineData(@"D:\Jeux\Steam", @"D:\Jeux\Steam")]
    public void Anonymizes_user_name(string path, string expected) =>
        Assert.Equal(expected, AiPromptBuilder.AnonymizePath(path));

    [Fact]
    public void Prompt_contains_metadata_and_rule_hint_but_not_user_name()
    {
        var root = Dir(@"C:\", Dir("Users", Dir("Lam", Dir("Stuff", File("movie.mkv", 5_000_000), File("notes.txt", 10)))));
        var stuff = root.Children[0].Children[0].Children[0];
        var hint = new FolderInsight(stuff, stuff, FolderCategory.Cache, CleanupSafety.Caution, "Dossier de cache", "x", null, InsightSource.Rule, "r");

        var messages = AiPromptBuilder.Build(NodeProfile.Build(stuff), hint);

        Assert.Equal("system", messages[0].Role);
        var user = messages[1].Content;
        Assert.Contains("<utilisateur>", user);
        Assert.DoesNotContain("Lam", user);
        Assert.Contains(".mkv", user);
        Assert.Contains("movie.mkv", user);
        Assert.Contains("Dossier de cache", user);
    }

    [Fact]
    public void Parses_json_answer_even_inside_code_fence()
    {
        var a = AiFolderExplainer.Parse("```json\n{\"titre\":\"Cache Spotify\",\"explication\":\"Musique en cache.\",\"suggestion\":\"Videz-le dans Spotify.\",\"securite\":\"supprimable\"}\n```");
        Assert.Equal("Cache Spotify", a.Title);
        Assert.Equal("Musique en cache.", a.Explanation);
        Assert.Equal("Videz-le dans Spotify.", a.Suggestion);
        Assert.Equal(CleanupSafety.Safe, a.Safety);
    }

    [Fact]
    public void Falls_back_to_raw_text_when_not_json()
    {
        var a = AiFolderExplainer.Parse("Je ne sais pas.");
        Assert.Equal("Je ne sais pas.", a.Explanation);
        Assert.Equal(CleanupSafety.Unknown, a.Safety);
    }

    [Fact]
    public async Task Client_posts_chat_completion_with_bearer_key()
    {
        var handler = new FakeHandler(HttpStatusCode.OK,
            """{"choices":[{"message":{"role":"assistant","content":" Bonjour "}}]}""");
        var settings = new AiSettings { Enabled = true, Endpoint = "https://example.test/v1beta/openai", Model = "m1", ApiKey = "k" };
        var client = new OpenAiCompatibleClient(new HttpClient(handler), settings);

        var text = await client.CompleteAsync([AiMessage.User("salut")]);

        Assert.Equal("Bonjour", text);
        Assert.Equal("https://example.test/v1beta/openai/chat/completions", handler.LastRequest!.RequestUri!.ToString());
        Assert.Equal("Bearer k", handler.LastRequest.Headers.Authorization!.ToString());
        Assert.Contains("\"model\":\"m1\"", handler.LastBody);
        Assert.Contains("\"content\":\"salut\"", handler.LastBody);
    }

    [Fact]
    public async Task Client_turns_http_errors_into_readable_messages()
    {
        var handler = new FakeHandler(HttpStatusCode.TooManyRequests, """[{"error":{"code":429,"message":"Resource exhausted"}}]""");
        var settings = new AiSettings { Enabled = true, Endpoint = "https://example.test/", Model = "m", ApiKey = "k" };
        var client = new OpenAiCompatibleClient(new HttpClient(handler), settings);

        var ex = await Assert.ThrowsAsync<AiException>(() => client.CompleteAsync([AiMessage.User("x")]));
        Assert.Contains("Quota", ex.Message);
        Assert.Contains("Resource exhausted", ex.Message);
    }

    [Fact]
    public async Task Lists_chat_models_without_prefix_and_non_chat_models()
    {
        var handler = new FakeHandler(HttpStatusCode.OK,
            """{"object":"list","data":[{"id":"models/gemini-b-flash"},{"id":"models/gemini-embedding-001"},{"id":"models/gemini-a-pro"},{"id":"models/imagen-4"}]}""");
        var settings = new AiSettings { Enabled = true, Endpoint = "https://example.test/v1beta/openai/", Model = "m", ApiKey = "k" };
        var client = new OpenAiCompatibleClient(new HttpClient(handler), settings);

        var models = await client.ListModelsAsync();

        Assert.Equal(["gemini-a-pro", "gemini-b-flash"], models);
        Assert.Equal("https://example.test/v1beta/openai/models", handler.LastRequest!.RequestUri!.ToString());
        Assert.Equal(HttpMethod.Get, handler.LastRequest.Method);
    }

    [Fact]
    public async Task Explainer_uses_cache_on_second_call()
    {
        var fake = new FakeClient("""{"titre":"T","explication":"E","suggestion":"S","securite":"garder"}""");
        var explainer = new AiFolderExplainer(fake, new AiAnswerCache(), "m");
        var node = Dir(@"D:\", Dir("Thing", File("a", 1))).Children[0];

        var first = await explainer.ExplainAsync(node, null);
        var second = await explainer.ExplainAsync(node, null);

        Assert.Equal(1, fake.Calls);
        Assert.Equal(InsightSource.Ai, first.Source);
        Assert.Equal(CleanupSafety.Keep, second.Safety);
        Assert.Equal("T", second.Title);
    }

    [Fact]
    public void Cache_persists_to_file()
    {
        var path = Path.Combine(Path.GetTempPath(), $"mopdisk-cache-{Guid.NewGuid():N}.json");
        try
        {
            new AiAnswerCache(path).Set("k", new AiAnswer("T", "E", null, CleanupSafety.Safe));
            Assert.True(new AiAnswerCache(path).TryGet("k", out var a));
            Assert.Equal(CleanupSafety.Safe, a!.Safety);
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    [Theory]
    [InlineData(true, "https://x.test/", "m", "key", true)]
    [InlineData(false, "https://x.test/", "m", "key", false)]
    [InlineData(true, "https://x.test/", "m", "", false)]
    [InlineData(true, "http://x.test/", "m", "key", false)]
    [InlineData(true, "http://localhost:11434/v1/", "qwen", "", true)]
    public void Settings_usability(bool enabled, string endpoint, string model, string key, bool expected) =>
        Assert.Equal(expected, new AiSettings { Enabled = enabled, Endpoint = endpoint, Model = model, ApiKey = key }.IsUsable);

    private sealed class FakeHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string LastBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            LastBody = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FakeClient(string reply) : IAiClient
    {
        public int Calls { get; private set; }

        public Task<string> CompleteAsync(IReadOnlyList<AiMessage> messages, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(reply);
        }
    }
}
