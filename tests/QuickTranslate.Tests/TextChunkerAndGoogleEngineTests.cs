using System.Net;
using System.Text;
using QuickTranslate.Core.Translation;
using QuickTranslate.Tests.Helpers;

namespace QuickTranslate.Tests;

public class TextChunkerTests
{
    [Fact]
    public void Short_text_is_a_single_chunk_preserving_whitespace()
    {
        var chunks = TextChunker.Split("  oi mundo \n", 100);
        var chunk = Assert.Single(chunks);
        Assert.Equal("  ", chunk.Leading);
        Assert.Equal("oi mundo", chunk.Content);
        Assert.Equal(" \n", chunk.Trailing);
    }

    [Fact]
    public void Long_text_is_split_at_line_breaks_and_reassembles_exactly()
    {
        var text = string.Join("\n", Enumerable.Range(0, 50).Select(i => $"Linha número {i} com algum texto."));
        var chunks = TextChunker.Split(text, 200);
        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True((c.Leading + c.Content + c.Trailing).Length <= 200));
        Assert.Equal(text, string.Concat(chunks.Select(c => c.Leading + c.Content + c.Trailing)));
    }

    [Fact]
    public void Text_without_break_points_never_splits_a_surrogate_pair()
    {
        var text = string.Concat(Enumerable.Repeat("😀", 101));
        var chunks = TextChunker.Split(text, 101);
        Assert.All(chunks, c => Assert.False(char.IsHighSurrogate(c.Content[^1])));
        Assert.Equal(text, string.Concat(chunks.Select(c => c.Content)));
    }
}

public class GoogleTranslateEngineTests
{
    private const string SampleResponse =
        "[[[\"Hello guys.\\n\",\"Olá pessoal.\\n\",null,null,3],[\"How are you?\",\"Como vocês estão?\",null,null,3]],null,\"pt\",null,null,null,null,[]]";

    private static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Concatenates_segments_and_reports_detected_language()
    {
        var handler = new StubHandler(_ => Json(SampleResponse));
        var engine = new GoogleTranslateEngine(new HttpClient(handler));

        var result = await engine.TranslateAsync(new TranslationRequest("Olá pessoal.\nComo vocês estão?", "pt", "en"), default);

        Assert.Equal("Hello guys.\nHow are you?", result.Text);
        Assert.Equal("pt", result.DetectedSourceLanguage);
        Assert.Equal(GoogleTranslateEngine.EngineId, result.EngineId);
    }

    [Fact]
    public async Task Sends_text_in_post_body_not_in_the_url()
    {
        var handler = new StubHandler(_ => Json(SampleResponse));
        var engine = new GoogleTranslateEngine(new HttpClient(handler));

        await engine.TranslateAsync(new TranslationRequest("segredo & ação", "pt", "en"), default);

        var call = Assert.Single(handler.Calls);
        Assert.Contains("sl=pt", call.Url);
        Assert.Contains("tl=en", call.Url);
        Assert.DoesNotContain("segredo", call.Url);
        Assert.Contains("q=segredo+%26+a%C3%A7%C3%A3o", call.Body);
    }

    [Fact]
    public async Task Preserves_leading_and_trailing_whitespace()
    {
        var engine = new GoogleTranslateEngine(new HttpClient(new StubHandler(_ => Json(SampleResponse))));
        var result = await engine.TranslateAsync(new TranslationRequest("  oi\n\n", "pt", "en"), default);
        Assert.StartsWith("  ", result.Text);
        Assert.EndsWith("\n\n", result.Text);
    }

    [Fact]
    public async Task Long_text_is_sent_in_multiple_requests()
    {
        var handler = new StubHandler(_ => Json("[[[\"x\",\"y\"]],null,\"pt\"]"));
        var engine = new GoogleTranslateEngine(new HttpClient(handler));
        var text = string.Join("\n", Enumerable.Range(0, 400).Select(i => $"Esta é a linha de número {i}."));

        await engine.TranslateAsync(new TranslationRequest(text, "pt", "en"), default);

        Assert.True(handler.Calls.Count > 1);
    }

    [Fact]
    public async Task Blank_text_does_not_call_the_service()
    {
        var handler = new StubHandler(_ => Json(SampleResponse));
        var engine = new GoogleTranslateEngine(new HttpClient(handler));
        var result = await engine.TranslateAsync(new TranslationRequest("   ", "pt", "en"), default);
        Assert.Equal("   ", result.Text);
        Assert.Empty(handler.Calls);
    }

    private static GoogleTranslateEngine FastRetry(StubHandler handler) =>
        new(new HttpClient(handler), null, _ => TimeSpan.Zero);

    [Fact]
    public async Task Persistent_http_429_is_a_transient_error_after_two_retries()
    {
        var handler = new StubHandler(_ => Json("", HttpStatusCode.TooManyRequests));
        var ex = await Assert.ThrowsAnyAsync<TranslationException>(() =>
            FastRetry(handler).TranslateAsync(new TranslationRequest("oi", "pt", "en"), default));
        Assert.True(ex.IsTransient);
        Assert.Equal(3, handler.Calls.Count); // 1 tentativa + 2 novas tentativas
    }

    [Fact]
    public async Task Retries_politely_after_429_and_succeeds()
    {
        var calls = 0;
        var handler = new StubHandler(_ => ++calls < 3 ? Json("", HttpStatusCode.TooManyRequests) : Json(SampleResponse));
        var result = await FastRetry(handler).TranslateAsync(new TranslationRequest("oi", "pt", "en"), default);
        Assert.Equal("Hello guys.\nHow are you?", result.Text);
        Assert.Equal(3, handler.Calls.Count);
    }

    [Fact]
    public async Task Does_not_retry_other_client_errors()
    {
        var handler = new StubHandler(_ => Json("", HttpStatusCode.Forbidden));
        await Assert.ThrowsAsync<TranslationException>(() =>
            FastRetry(handler).TranslateAsync(new TranslationRequest("oi", "pt", "en"), default));
        Assert.Single(handler.Calls);
    }

    [Fact]
    public async Task Cancellation_during_retry_wait_is_honored()
    {
        using var cts = new CancellationTokenSource();
        var handler = new StubHandler(_ => { cts.Cancel(); return Json("", HttpStatusCode.TooManyRequests); });
        var engine = new GoogleTranslateEngine(new HttpClient(handler), null, _ => TimeSpan.FromSeconds(30));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            engine.TranslateAsync(new TranslationRequest("oi", "pt", "en"), cts.Token));
    }

    [Fact]
    public async Task Http_403_is_not_transient()
    {
        var engine = new GoogleTranslateEngine(new HttpClient(new StubHandler(_ => Json("", HttpStatusCode.Forbidden))));
        var ex = await Assert.ThrowsAsync<TranslationException>(() =>
            engine.TranslateAsync(new TranslationRequest("oi", "pt", "en"), default));
        Assert.False(ex.IsTransient);
    }

    [Theory]
    [InlineData("não é json")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("[1,2,3]")]
    public async Task Unexpected_payload_becomes_translation_exception(string body)
    {
        var engine = new GoogleTranslateEngine(new HttpClient(new StubHandler(_ => Json(body))));
        await Assert.ThrowsAsync<TranslationException>(() =>
            engine.TranslateAsync(new TranslationRequest("oi", "pt", "en"), default));
    }

    [Fact]
    public async Task Network_failure_becomes_transient_translation_exception()
    {
        var engine = new GoogleTranslateEngine(new HttpClient(new StubHandler(_ => throw new HttpRequestException("boom"))));
        var ex = await Assert.ThrowsAsync<TranslationException>(() =>
            engine.TranslateAsync(new TranslationRequest("oi", "pt", "en"), default));
        Assert.True(ex.IsTransient);
        Assert.DoesNotContain("oi", ex.Message);
    }
}
