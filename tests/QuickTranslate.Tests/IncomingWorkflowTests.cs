using QuickTranslate.Core.Settings;
using QuickTranslate.Core.Translation;
using QuickTranslate.Core.Workflow;
using QuickTranslate.Tests.Helpers;

namespace QuickTranslate.Tests;

public class IncomingWorkflowTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeForeground _fg = new();
    private readonly FakeDesktop _desktop;
    private readonly FakeNotifier _notifier = new();
    private readonly FakeConsent _consent = new();
    private readonly FakePresenter _presenter = new();
    private readonly SettingsStore _settings;
    private readonly FakeEngine _engine;
    private readonly IncomingTranslationWorkflow _workflow;

    public IncomingWorkflowTests()
    {
        _desktop = new FakeDesktop(_fg) { FieldText = "texto que o usuário está digitando" };
        _settings = new SettingsStore(_dir.File("settings.json"));
        _settings.Load();
        _settings.Current.Privacy.ConsentedEngines.Add("fake");
        _settings.Current.Engines = new() { new EngineEntry("fake", true) };

        _engine = new FakeEngine("fake", r => $"[{r.SourceLanguage}>{r.TargetLanguage}] " + r.Text, external: true, detected: "en");
        _workflow = new IncomingTranslationWorkflow(
            _fg, _desktop, _desktop, new TranslationService(new[] { _engine }), _settings, _consent, _notifier, _presenter);
    }

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Translates_the_selection_with_auto_detect_to_the_incoming_language()
    {
        _desktop.Selection = "Hello there";

        var result = await _workflow.RunAsync();

        Assert.Equal(WorkflowStatus.Success, result.Status);
        var shown = Assert.Single(_presenter.Shown);
        Assert.Equal("[auto>pt] Hello there", shown.Text);
        Assert.Equal("Fake fake", shown.EngineName);
    }

    [Fact]
    public async Task Never_writes_to_the_source_app_and_restores_the_clipboard()
    {
        _desktop.Selection = "Hello";
        _desktop.ClipboardText = "meu texto copiado";

        await _workflow.RunAsync();

        Assert.Equal("texto que o usuário está digitando", _desktop.FieldText);
        Assert.False(_desktop.SelectAllActive);
        Assert.Equal(0, _desktop.EnterCount);
        Assert.Equal("meu texto copiado", _desktop.RestoredText);
    }

    [Fact]
    public async Task Without_selection_uses_the_text_the_user_already_copied()
    {
        _desktop.Selection = null;
        _desktop.ClipboardText = "Copied message";

        var result = await _workflow.RunAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal("[auto>pt] Copied message", Assert.Single(_presenter.Shown).Text);
        Assert.Equal("Copied message", _desktop.ClipboardText);
    }

    [Fact]
    public async Task Without_selection_or_clipboard_text_warns_and_shows_nothing()
    {
        _desktop.Selection = null;
        _desktop.ClipboardText = null;

        var result = await _workflow.RunAsync();

        Assert.Equal(WorkflowStatus.NoText, result.Status);
        Assert.Empty(_presenter.Shown);
    }

    [Fact]
    public async Task Ignores_applications_that_are_not_allowed()
    {
        _fg.Current = new ForegroundWindowInfo(5, "notepad");
        _desktop.Selection = "Hello";

        var result = await _workflow.RunAsync();

        Assert.Equal(WorkflowStatus.AppNotAllowed, result.Status);
        Assert.Empty(_engine.Requests);
        Assert.Empty(_presenter.Shown);
    }

    [Fact]
    public async Task Without_consent_asks_and_translates_nothing_when_denied()
    {
        _settings.Current.Privacy.ConsentedEngines.Clear();
        _consent.Answer = false;
        _desktop.Selection = "Hello";

        var result = await _workflow.RunAsync();

        Assert.Equal(WorkflowStatus.ConsentDenied, result.Status);
        Assert.Equal(1, _consent.Asked);
        Assert.Empty(_engine.Requests);
        Assert.Empty(_presenter.Shown);
    }

    [Fact]
    public async Task Respects_the_text_length_limit()
    {
        _settings.Current.Advanced.MaxTextLength = 100;
        _desktop.Selection = new string('a', 101);

        var result = await _workflow.RunAsync();

        Assert.Equal(WorkflowStatus.TextTooLong, result.Status);
        Assert.Empty(_engine.Requests);
    }

    [Fact]
    public async Task Preserves_technical_content_in_the_received_message()
    {
        _desktop.Selection = "Run sudo apt install nginx -y then open https://example.com";

        await _workflow.RunAsync();

        var request = Assert.Single(_engine.Requests);
        Assert.DoesNotContain("nginx", request);
        Assert.DoesNotContain("example.com", request);
        Assert.Contains("sudo apt install nginx -y", Assert.Single(_presenter.Shown).Text);
    }

    [Fact]
    public async Task Does_not_log_message_content()
    {
        var log = new SpyLog();
        var workflow = new IncomingTranslationWorkflow(
            _fg, _desktop, _desktop, new TranslationService(new[] { _engine }, log), _settings, _consent, _notifier, _presenter, log);
        _desktop.Selection = "segredo-super-confidencial";

        await workflow.RunAsync();

        Assert.DoesNotContain(log.Lines, l => l.Contains("segredo-super-confidencial"));
        Assert.DoesNotContain(_notifier.Messages, m => m.Message.Contains("segredo-super-confidencial"));
    }
}
