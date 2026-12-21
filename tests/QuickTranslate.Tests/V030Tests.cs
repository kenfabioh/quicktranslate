using System.Net;
using System.Text;
using System.Text.Json;
using QuickTranslate.Core.Protection;
using QuickTranslate.Core.Settings;
using QuickTranslate.Core.Translation;
using QuickTranslate.Core.Workflow;
using QuickTranslate.Tests.Helpers;

namespace QuickTranslate.Tests;

public class GlossaryTranslationTests
{
    private static ProtectedContent Protect(string text, params GlossaryEntry[] entries) =>
        new ContentProtector(null, entries).Protect(text);

    [Fact]
    public void Custom_translation_replaces_the_term_after_restore()
    {
        var c = Protect("o servidor caiu", new GlossaryEntry("servidor", "server"));

        Assert.DoesNotContain("servidor", c.Text);
        Assert.Equal("the server went down", c.Restore("the [[QT0]] went down"));
    }

    [Theory]
    [InlineData("Servidor novo", "Server novo")]
    [InlineData("SERVIDOR novo", "SERVER novo")]
    [InlineData("servidor novo", "server novo")]
    public void Replacement_follows_the_case_of_the_original(string text, string expected)
    {
        var c = Protect(text, new GlossaryEntry("servidor", "server"));
        Assert.Equal(expected, c.Restore(c.Text));
    }

    [Fact]
    public void Only_whole_words_match()
    {
        var c = Protect("servidores e servidor", new GlossaryEntry("servidor", "server"));
        Assert.Equal("servidores e server", c.Restore(c.Text));
    }

    [Fact]
    public void Longest_term_wins_and_adjacent_entries_are_not_merged()
    {
        var c = Protect("banco de dados banco", new GlossaryEntry("banco", "bank"), new GlossaryEntry("banco de dados", "database"));
        Assert.Equal("database bank", c.Restore(c.Text));

        var adjacent = Protect("deploy build", new GlossaryEntry("deploy", "release"), new GlossaryEntry("build", "compile"));
        Assert.Equal("release compile", adjacent.Restore(adjacent.Text));
    }

    [Fact]
    public void Glossary_entry_inside_code_or_url_is_left_alone()
    {
        var c = Protect("veja `servidor` e https://servidor.example.com agora", new GlossaryEntry("servidor", "server"));
        Assert.Equal("veja `servidor` e https://servidor.example.com agora", c.Restore(c.Text));
    }

    [Fact]
    public async Task Service_applies_the_entry_even_with_the_segmented_fallback()
    {
        // O motor destrói os marcadores: a tradução por segmentos ainda aplica a tradução fixa.
        var engine = new FakeEngine("e", r => r.Text.Replace("o ", "the ").Replace("[[QT0]]", "").Replace("[[QT1]]", ""));
        var service = new TranslationService(new[] { engine });

        var outcome = await service.TranslateAsync("o servidor caiu",
            new TranslateOptions("pt", "en", new[] { "e" }, _ => true, Array.Empty<string>(), new[] { new GlossaryEntry("servidor", "server") }), default);

        Assert.True(outcome.UsedSegmentedFallback);
        Assert.Contains("server", outcome.Text);
    }

    [Fact]
    public async Task Text_with_only_a_glossary_term_is_replaced_without_calling_the_engine()
    {
        var engine = new FakeEngine("e", r => "NÃO DEVERIA CHAMAR");
        var service = new TranslationService(new[] { engine });

        var outcome = await service.TranslateAsync("servidor",
            new TranslateOptions("pt", "en", new[] { "e" }, _ => true, Array.Empty<string>(), new[] { new GlossaryEntry("servidor", "server") }), default);

        Assert.Equal("server", outcome.Text);
        Assert.False(outcome.NothingToTranslate);
        Assert.Empty(engine.Requests);
    }

    [Fact]
    public void Settings_normalize_entries()
    {
        var s = new AppSettings();
        s.Glossary.Entries = new() { new(" servidor ", " server "), new("Servidor", "x"), new("", "y") };
        s.Normalize();
        Assert.Equal(new[] { new GlossaryEntry("servidor", "server") }, s.Glossary.Entries);
    }
}

public class ProfileAndDetectionTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeForeground _fg = new();
    private readonly FakeDesktop _desktop;
    private readonly FakeNotifier _notifier = new();
    private readonly FakeConsent _consent = new();
    private readonly SettingsStore _settings;

    public ProfileAndDetectionTests()
    {
        _desktop = new FakeDesktop(_fg) { FieldText = "Olá" };
        _settings = new SettingsStore(_dir.File("settings.json"));
        _settings.Load();
        _settings.Current.Advanced.PasteDelayMs = 50;
        _settings.Current.Apps.AllowedProcesses = new() { "Discord", "Telegram" };
        _settings.Current.Privacy.ConsentedEngines.AddRange(new[] { "a", "b" });
        _settings.Current.Engines = new() { new EngineEntry("a", true), new EngineEntry("b", false) };
    }

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Profile_overrides_languages_and_engine_only_for_its_app()
    {
        var s = _settings.Current;
        s.Apps.Profiles.Add(new AppProfile { Process = "Telegram", OutgoingTarget = "es", IncomingTarget = "en", PreferredEngine = "b" });

        var tg = OutgoingTranslationWorkflow.BuildOptions(s, false, "telegram.exe");
        Assert.Equal("es", tg.Target);
        Assert.Equal("pt", tg.Source);
        Assert.Equal(new[] { "b", "a" }, tg.EnabledEngineIds);
        Assert.Equal("en", OutgoingTranslationWorkflow.BuildOptions(s, true, "Telegram").Target);

        var dc = OutgoingTranslationWorkflow.BuildOptions(s, false, "Discord");
        Assert.Equal("en", dc.Target);
        Assert.Equal(new[] { "a" }, dc.EnabledEngineIds);
    }

    [Fact]
    public async Task Outgoing_workflow_uses_the_profile_target_language()
    {
        _settings.Current.Apps.Profiles.Add(new AppProfile { Process = "Discord", OutgoingTarget = "fr" });
        var engine = new FakeEngine("a", r => $"[{r.TargetLanguage}] {r.Text}", external: true);
        var wf = new OutgoingTranslationWorkflow(_fg, _desktop, _desktop, new TranslationService(new[] { engine }), _settings, _consent, _notifier);

        var result = await wf.RunAsync(false);

        Assert.True(result.IsSuccess);
        Assert.StartsWith("[fr]", _desktop.FieldText);
    }

    [Fact]
    public async Task Auto_detect_that_matches_the_target_leaves_the_text_untouched()
    {
        _settings.Current.Languages.OutgoingSource = "auto";
        _settings.Current.Languages.OutgoingTarget = "pt";
        var engine = new FakeEngine("a", r => "traduzido", external: true); // FakeEngine detecta "pt"
        var wf = new OutgoingTranslationWorkflow(_fg, _desktop, _desktop, new TranslationService(new[] { engine }), _settings, _consent, _notifier);

        var result = await wf.RunAsync(false);

        Assert.Equal(WorkflowStatus.AlreadyInTarget, result.Status);
        Assert.Equal("Olá", _desktop.FieldText);
        Assert.Equal(0, _desktop.EnterCount);
    }

    [Fact]
    public async Task Auto_detect_still_translates_when_language_differs()
    {
        _settings.Current.Languages.OutgoingSource = "auto";
        var engine = new FakeEngine("a", r => "Hello", external: true); // detecta "pt", alvo "en"
        var wf = new OutgoingTranslationWorkflow(_fg, _desktop, _desktop, new TranslationService(new[] { engine }), _settings, _consent, _notifier);

        Assert.True((await wf.RunAsync(true)).IsSuccess);
        Assert.Equal("Hello", _desktop.FieldText);
    }

    [Fact]
    public async Task Incoming_message_already_in_the_target_language_is_not_shown()
    {
        var presenter = new FakePresenter();
        _desktop.Selection = "Olá, tudo bem?";
        var engine = new FakeEngine("a", r => "igual", external: true); // detecta "pt"; alvo recebido "pt"
        var wf = new IncomingTranslationWorkflow(_fg, _desktop, _desktop, new TranslationService(new[] { engine }),
            _settings, _consent, _notifier, presenter);

        var result = await wf.RunAsync();

        Assert.Equal(WorkflowStatus.AlreadyInTarget, result.Status);
        Assert.Empty(presenter.Shown);
    }

    [Theory]
    [InlineData("pt-BR", "pt", true)]
    [InlineData("zh-CN", "ZH", true)]
    [InlineData("en", "pt", false)]
    [InlineData("", "pt", false)]
    [InlineData(null, null, false)]
    public void Same_language_ignores_region_and_case(string? a, string? b, bool expected) =>
        Assert.Equal(expected, LanguageCatalog.SameLanguage(a, b));

    [Fact]
    public void Profiles_are_normalized_and_roundtrip()
    {
        var path = _dir.File("p.json");
        var store = new SettingsStore(path);
        store.Load();
        store.Current.Apps.Profiles = new() { new AppProfile { Process = "Telegram.exe", OutgoingTarget = "es" }, new AppProfile { Process = "telegram" }, new AppProfile { Process = " " } };
        store.Current.Normalize();
        store.Current.Glossary.Entries.Add(new GlossaryEntry("servidor", "server"));
        store.Save();

        var loaded = new SettingsStore(path).Load();
        Assert.Equal("Telegram", Assert.Single(loaded.Apps.Profiles).Process);
        Assert.Equal("es", loaded.Apps.Profiles[0].OutgoingTarget);
        Assert.Equal(new GlossaryEntry("servidor", "server"), Assert.Single(loaded.Glossary.Entries));
    }
}

public class OllamaEngineTests
{
    private static HttpResponseMessage Json(HttpStatusCode code, string body) =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static OllamaEngine Create(StubHandler h, string? url = "http://localhost:11434", string? model = "gemma3:4b") =>
        new(new HttpClient(h), () => url, () => model);

    [Fact]
    public async Task Posts_chat_request_with_translation_instructions_and_reads_the_message()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, """{"message":{"role":"assistant","content":"  Hello world \n"},"done":true}"""));

        var result = await Create(handler).TranslateAsync(new TranslationRequest("Olá mundo", "pt", "en"), default);

        Assert.Equal("Hello world", result.Text);
        var call = Assert.Single(handler.Calls);
        Assert.Equal("http://localhost:11434/api/chat", call.Url);
        using var body = JsonDocument.Parse(call.Body);
        Assert.Equal("gemma3:4b", body.RootElement.GetProperty("model").GetString());
        Assert.False(body.RootElement.GetProperty("stream").GetBoolean());
        var messages = body.RootElement.GetProperty("messages");
        Assert.Contains("Portuguese to English", messages[0].GetProperty("content").GetString());
        Assert.Contains("[[QT0]]", messages[0].GetProperty("content").GetString());
        Assert.Equal("Olá mundo", messages[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task Auto_source_asks_the_model_to_detect_the_language()
    {
        var handler = new StubHandler(_ => Json(HttpStatusCode.OK, """{"message":{"content":"Olá"}}"""));
        await Create(handler).TranslateAsync(new TranslationRequest("Hello", "auto", "pt"), default);
        using var body = JsonDocument.Parse(handler.Calls[0].Body);
        Assert.Contains("detect", body.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());
    }

    [Theory]
    [InlineData("http://localhost:11434", false, true)]
    [InlineData("http://127.0.0.1:11434", false, true)]
    [InlineData("http://192.168.0.5:11434", true, true)]
    [InlineData("", true, false)]
    public void Only_loopback_is_local(string url, bool external, bool configured)
    {
        var engine = Create(new StubHandler(_ => Json(HttpStatusCode.OK, "{}")), url);
        Assert.Equal(configured, engine.IsConfigured);
        if (configured) Assert.Equal(external, engine.RequiresExternalService);
    }

    [Fact]
    public void Without_a_model_it_is_not_configured()
    {
        Assert.False(Create(new StubHandler(_ => Json(HttpStatusCode.OK, "{}")), model: " ").IsConfigured);
    }

    [Theory]
    [InlineData(404, false)]
    [InlineData(500, true)]
    public async Task Maps_errors_without_leaking_the_text(int status, bool transient)
    {
        var ex = await Assert.ThrowsAsync<TranslationException>(() =>
            Create(new StubHandler(_ => Json((HttpStatusCode)status, "{}"))).TranslateAsync(new TranslationRequest("texto-secreto", "pt", "en"), default));
        Assert.Equal(transient, ex.IsTransient);
        Assert.DoesNotContain("texto-secreto", ex.Message);
    }

    [Fact]
    public async Task Empty_or_malformed_answer_is_a_translation_failure()
    {
        await Assert.ThrowsAsync<TranslationException>(() =>
            Create(new StubHandler(_ => Json(HttpStatusCode.OK, """{"message":{"content":"  "}}"""))).TranslateAsync(new TranslationRequest("a", "pt", "en"), default));
        await Assert.ThrowsAsync<TranslationException>(() =>
            Create(new StubHandler(_ => Json(HttpStatusCode.OK, "não é json"))).TranslateAsync(new TranslationRequest("a", "pt", "en"), default));
    }

    [Fact]
    public async Task A_model_that_drops_markers_falls_back_to_segments()
    {
        var handler = new StubHandler(r => Json(HttpStatusCode.OK, JsonSerializer.Serialize(new { message = new { content = "see it now" } })));
        var service = new TranslationService(new ITranslationEngine[] { Create(handler) });

        var outcome = await service.TranslateAsync("veja https://example.com agora",
            new TranslateOptions("pt", "en", new[] { OllamaEngine.EngineId }, _ => true, Array.Empty<string>()), default);

        Assert.True(outcome.UsedSegmentedFallback);
        Assert.Contains("https://example.com", outcome.Text);
    }
}
