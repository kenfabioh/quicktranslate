using System.Net;
using System.Text;
using System.Text.Json;
using QuickTranslate.Core.Translation;
using QuickTranslate.Tests.Helpers;

namespace QuickTranslate.Tests;

public class DeepLEngineTests
{
    private static HttpResponseMessage Json(HttpStatusCode code, string body) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static (DeepLEngine Engine, StubHandler Handler, List<string?> Auth) Create(
        Func<HttpRequestMessage, HttpResponseMessage> responder, string? key = "abc:fx")
    {
        var auth = new List<string?>();
        var handler = new StubHandler(r => { auth.Add(r.Headers.Authorization?.ToString() ?? string.Join(",", r.Headers.GetValues("Authorization"))); return responder(r); });
        return (new DeepLEngine(new HttpClient(handler), () => key), handler, auth);
    }

    [Fact]
    public async Task Sends_post_json_with_auth_header_and_never_puts_text_in_the_url()
    {
        var (engine, handler, auth) = Create(_ => Json(HttpStatusCode.OK,
            """{"translations":[{"detected_source_language":"PT","text":"Hello world"}]}"""));

        var result = await engine.TranslateAsync(new TranslationRequest("Olá mundo", "pt", "en"), default);

        Assert.Equal("Hello world", result.Text);
        Assert.Equal("pt", result.DetectedSourceLanguage);
        var call = Assert.Single(handler.Calls);
        Assert.StartsWith("https://api-free.deepl.com/v2/translate", call.Url);
        Assert.DoesNotContain("Ol", call.Url);
        Assert.Equal("DeepL-Auth-Key abc:fx", Assert.Single(auth));
        using var body = JsonDocument.Parse(call.Body);
        Assert.Equal("Olá mundo", body.RootElement.GetProperty("text")[0].GetString());
        Assert.Equal("EN-US", body.RootElement.GetProperty("target_lang").GetString());
        Assert.Equal("PT", body.RootElement.GetProperty("source_lang").GetString());
    }

    [Fact]
    public async Task Auto_source_omits_source_lang_and_portuguese_target_is_brazilian()
    {
        var (engine, handler, _) = Create(_ => Json(HttpStatusCode.OK, """{"translations":[{"text":"Olá"}]}"""));

        await engine.TranslateAsync(new TranslationRequest("Hello", "auto", "pt"), default);

        using var body = JsonDocument.Parse(handler.Calls[0].Body);
        Assert.False(body.RootElement.TryGetProperty("source_lang", out _));
        Assert.Equal("PT-BR", body.RootElement.GetProperty("target_lang").GetString());
    }

    [Theory]
    [InlineData(403, false)]
    [InlineData(456, false)]
    [InlineData(429, true)]
    [InlineData(500, true)]
    public async Task Maps_http_errors_without_leaking_the_text(int status, bool transient)
    {
        var (engine, _, _) = Create(_ => Json((HttpStatusCode)status, """{"message":"erro"}"""));

        var ex = await Assert.ThrowsAsync<TranslationException>(() =>
            engine.TranslateAsync(new TranslationRequest("texto-secreto", "pt", "en"), default));

        Assert.Equal(transient, ex.IsTransient);
        Assert.DoesNotContain("texto-secreto", ex.Message);
        Assert.Equal(DeepLEngine.EngineId, ex.EngineId);
    }

    [Fact]
    public async Task Malformed_response_becomes_translation_exception()
    {
        var (engine, _, _) = Create(_ => Json(HttpStatusCode.OK, """{"foo":1}"""));
        await Assert.ThrowsAsync<TranslationException>(() => engine.TranslateAsync(new TranslationRequest("a", "pt", "en"), default));
    }

    [Fact]
    public void Is_not_configured_without_a_key()
    {
        var (engine, _, _) = Create(_ => Json(HttpStatusCode.OK, "{}"), key: " ");
        Assert.False(engine.IsConfigured);
        Assert.True(engine.RequiresExternalService);
    }

    [Fact]
    public async Task Marker_text_survives_through_the_translation_service()
    {
        var (engine, _, _) = Create(r => Json(HttpStatusCode.OK, """{"translations":[{"text":"See [[QT0]] now"}]}"""));
        var service = new TranslationService(new ITranslationEngine[] { engine });

        var outcome = await service.TranslateAsync("Veja https://example.com agora",
            new TranslateOptions("pt", "en", new[] { DeepLEngine.EngineId }, _ => true, Array.Empty<string>()), default);

        Assert.Equal("See https://example.com now", outcome.Text);
    }
}

public class LibreTranslateEngineTests
{
    private static HttpResponseMessage Json(HttpStatusCode code, string body) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static LibreTranslateEngine Create(StubHandler handler, string? url = "http://localhost:5000/", string? key = null) =>
        new(new HttpClient(handler), () => url, () => key);

    [Fact]
    public async Task Posts_json_to_translate_endpoint_with_optional_key()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, """{"translatedText":"Hello","detectedLanguage":{"language":"pt","confidence":90}}"""));
        var engine = Create(handler, "https://libre.example.org", "segredo");

        var result = await engine.TranslateAsync(new TranslationRequest("Olá", "auto", "en"), default);

        Assert.Equal("Hello", result.Text);
        Assert.Equal("pt", result.DetectedSourceLanguage);
        var call = Assert.Single(handler.Calls);
        Assert.Equal("https://libre.example.org/translate", call.Url);
        using var body = JsonDocument.Parse(call.Body);
        Assert.Equal("auto", body.RootElement.GetProperty("source").GetString());
        Assert.Equal("segredo", body.RootElement.GetProperty("api_key").GetString());
    }

    [Fact]
    public async Task Omits_api_key_when_not_configured()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, """{"translatedText":"Hi"}"""));
        await Create(handler).TranslateAsync(new TranslationRequest("Oi", "pt", "en"), default);
        using var body = JsonDocument.Parse(handler.Calls[0].Body);
        Assert.False(body.RootElement.TryGetProperty("api_key", out _));
    }

    [Theory]
    [InlineData("http://localhost:5000", false, true)]
    [InlineData("http://127.0.0.1:5000", false, true)]
    [InlineData("https://libre.example.org", true, true)]
    [InlineData("", true, false)]
    [InlineData("ftp://x", true, false)]
    [InlineData("não é url", true, false)]
    public void Only_loopback_instances_are_treated_as_local(string url, bool external, bool configured)
    {
        var engine = Create(new StubHandler(_ => Json(HttpStatusCode.OK, "{}")), url);
        Assert.Equal(configured, engine.IsConfigured);
        if (configured) Assert.Equal(external, engine.RequiresExternalService);
    }

    [Theory]
    [InlineData(400, false)]
    [InlineData(403, false)]
    [InlineData(429, true)]
    [InlineData(503, true)]
    public async Task Maps_http_errors_without_leaking_the_text(int status, bool transient)
    {
        var engine = Create(new StubHandler(_ => Json((HttpStatusCode)status, """{"error":"x"}""")));

        var ex = await Assert.ThrowsAsync<TranslationException>(() =>
            engine.TranslateAsync(new TranslationRequest("texto-secreto", "pt", "en"), default));

        Assert.Equal(transient, ex.IsTransient);
        Assert.DoesNotContain("texto-secreto", ex.Message);
    }

    [Fact]
    public async Task Unreachable_server_is_a_transient_failure()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("recusou"));
        var ex = await Assert.ThrowsAsync<TranslationException>(() =>
            Create(handler).TranslateAsync(new TranslationRequest("Oi", "pt", "en"), default));
        Assert.True(ex.IsTransient);
    }
}

public class ConfigurableEngineFallbackTests
{
    [Fact]
    public async Task Unconfigured_engines_are_skipped_and_the_next_one_is_used()
    {
        var unconfigured = new UnconfiguredEngine();
        var working = new FakeEngine("ok", r => "traduzido");
        var service = new TranslationService(new ITranslationEngine[] { unconfigured, working });

        var outcome = await service.TranslateAsync("Olá",
            new TranslateOptions("pt", "en", new[] { "sem-config", "ok" }, _ => true, Array.Empty<string>()), default);

        Assert.Equal("ok", outcome.EngineId);
        Assert.Equal(0, unconfigured.Calls);
    }

    [Fact]
    public async Task When_only_unconfigured_engines_are_enabled_the_error_explains_how_to_configure()
    {
        var service = new TranslationService(new ITranslationEngine[] { new UnconfiguredEngine() });

        var ex = await Assert.ThrowsAsync<NoEngineAvailableException>(() => service.TranslateAsync("Olá",
            new TranslateOptions("pt", "en", new[] { "sem-config" }, _ => true, Array.Empty<string>()), default));

        Assert.Contains("configure", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Falls_back_to_the_second_real_engine_when_the_first_is_rate_limited()
    {
        var failing = new ThrowingEngine("primeiro");
        var working = new FakeEngine("segundo", r => "ok");
        var service = new TranslationService(new ITranslationEngine[] { failing, working });

        var outcome = await service.TranslateAsync("Olá",
            new TranslateOptions("pt", "en", new[] { "primeiro", "segundo" }, _ => true, Array.Empty<string>()), default);

        Assert.Equal("segundo", outcome.EngineId);
        Assert.Equal(1, failing.Calls);
    }

    private sealed class UnconfiguredEngine : ITranslationEngine
    {
        public int Calls { get; private set; }
        public string Id => "sem-config";
        public string DisplayName => "Sem config";
        public bool RequiresExternalService => false;
        public string PrivacyNote => "";
        public bool IsConfigured => false;
        public string? ConfigurationHint => "Por favor, configure a chave.";

        public Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
        {
            Calls++;
            throw new InvalidOperationException("não deveria ser chamado");
        }
    }
}
