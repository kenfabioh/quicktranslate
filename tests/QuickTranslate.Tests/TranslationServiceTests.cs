using QuickTranslate.Core.Translation;
using QuickTranslate.Tests.Helpers;

namespace QuickTranslate.Tests;

public class TranslationServiceTests
{
    private static TranslateOptions Options(IReadOnlyList<string> engines, bool consent = true, params string[] glossary) =>
        new("pt", "en", engines, _ => consent, glossary);

    [Fact]
    public async Task Translates_and_restores_protected_content()
    {
        var engine = new FakeEngine("fake", r => r.Text.Replace("Veja", "See").Replace("e fale com", "and talk to"));
        var service = new TranslationService(new[] { engine });

        var outcome = await service.TranslateAsync("Veja https://a.com e fale com <@123456789012345678> 😀", Options(new[] { "fake" }), default);

        Assert.Equal("See https://a.com and talk to <@123456789012345678> 😀", outcome.Text);
        Assert.False(outcome.UsedSegmentedFallback);
        Assert.Equal("fake", outcome.EngineId);
        // O motor nunca recebe o conteúdo protegido.
        Assert.DoesNotContain("a.com", engine.Requests[0]);
        Assert.DoesNotContain("123456789012345678", engine.Requests[0]);
    }

    [Fact]
    public async Task Falls_back_to_the_next_engine_when_the_first_fails()
    {
        var bad = new ThrowingEngine("bad");
        var good = new FakeEngine("good", r => "OK:" + r.Text);
        var service = new TranslationService(new ITranslationEngine[] { bad, good });

        var outcome = await service.TranslateAsync("olá", Options(new[] { "bad", "good" }), default);

        Assert.Equal("OK:olá", outcome.Text);
        Assert.Equal("good", outcome.EngineId);
        Assert.Equal(1, bad.Calls);
    }

    [Fact]
    public async Task Throws_aggregate_when_all_engines_fail()
    {
        var service = new TranslationService(new ITranslationEngine[] { new ThrowingEngine("a"), new ThrowingEngine("b") });
        var ex = await Assert.ThrowsAsync<AllEnginesFailedException>(() =>
            service.TranslateAsync("olá", Options(new[] { "a", "b" }), default));
        Assert.Equal(2, ex.Failures.Count);
    }

    [Fact]
    public async Task Respects_engine_order_and_ignores_unknown_ids()
    {
        var first = new FakeEngine("first", r => "1");
        var second = new FakeEngine("second", r => "2");
        var service = new TranslationService(new ITranslationEngine[] { first, second });

        var outcome = await service.TranslateAsync("olá", Options(new[] { "ghost", "second", "first" }), default);

        Assert.Equal("2", outcome.Text);
        Assert.Empty(first.Requests);
    }

    [Fact]
    public async Task External_engine_without_consent_is_never_called()
    {
        var engine = new FakeEngine("ext", r => "x", external: true);
        var service = new TranslationService(new[] { engine });

        var ex = await Assert.ThrowsAsync<ConsentRequiredException>(() =>
            service.TranslateAsync("olá", Options(new[] { "ext" }, consent: false), default));

        Assert.Equal("ext", ex.EngineId);
        Assert.Empty(engine.Requests);
    }

    [Fact]
    public async Task Skips_engine_without_consent_and_uses_a_consented_one()
    {
        var ext = new FakeEngine("ext", r => "externo", external: true);
        var local = new FakeEngine("local", r => "local");
        var service = new TranslationService(new ITranslationEngine[] { ext, local });
        var options = new TranslateOptions("pt", "en", new[] { "ext", "local" }, id => id == "local", Array.Empty<string>());

        var outcome = await service.TranslateAsync("olá", options, default);

        Assert.Equal("local", outcome.Text);
        Assert.Empty(ext.Requests);
    }

    [Fact]
    public async Task Throws_when_no_engine_is_enabled()
    {
        var service = new TranslationService(new[] { new FakeEngine("x", r => r.Text) });
        await Assert.ThrowsAsync<NoEngineAvailableException>(() =>
            service.TranslateAsync("olá", Options(Array.Empty<string>()), default));
    }

    [Fact]
    public async Task Text_with_only_protected_content_is_returned_without_calling_engines()
    {
        var engine = new FakeEngine("fake", r => "NUNCA");
        var service = new TranslationService(new[] { engine });

        var outcome = await service.TranslateAsync("https://a.com 😀", Options(new[] { "fake" }), default);

        Assert.True(outcome.NothingToTranslate);
        Assert.Equal("https://a.com 😀", outcome.Text);
        Assert.Empty(engine.Requests);
    }

    [Fact]
    public async Task Uses_segmented_translation_when_the_engine_destroys_markers()
    {
        // Motor "ruim": remove todos os marcadores [[QTn]] da resposta.
        var engine = new FakeEngine("lossy", r =>
            System.Text.RegularExpressions.Regex.Replace(r.Text, @"\[\[QT\d+\]\]", "").Replace("Veja", "See").Replace("agora", "now"));
        var service = new TranslationService(new[] { engine });

        var outcome = await service.TranslateAsync("Veja https://a.com agora", Options(new[] { "lossy" }), default);

        Assert.True(outcome.UsedSegmentedFallback);
        Assert.Equal("See https://a.com now", outcome.Text);
    }

    [Fact]
    public async Task Glossary_terms_are_sent_protected()
    {
        var engine = new FakeEngine("fake", r => r.Text.Replace("reinicie o", "restart the"));
        var service = new TranslationService(new[] { engine });

        var outcome = await service.TranslateAsync("reinicie o Kubernetes", Options(new[] { "fake" }, true, "Kubernetes"), default);

        Assert.Equal("restart the Kubernetes", outcome.Text);
        Assert.DoesNotContain("Kubernetes", engine.Requests[0]);
    }

    [Fact]
    public async Task Log_never_contains_message_content()
    {
        var log = new SpyLog();
        var engine = new FakeEngine("fake", r => r.Text);
        var bad = new ThrowingEngine("bad");
        var service = new TranslationService(new ITranslationEngine[] { bad, engine }, log);

        await service.TranslateAsync("senha super secreta do servidor", Options(new[] { "bad", "fake" }), default);

        Assert.NotEmpty(log.Lines);
        Assert.All(log.Lines, l => Assert.DoesNotContain("secreta", l));
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        var service = new TranslationService(new[] { new FakeEngine("fake", r => r.Text) });
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.TranslateAsync("olá", Options(new[] { "fake" }), cts.Token));
    }
}
