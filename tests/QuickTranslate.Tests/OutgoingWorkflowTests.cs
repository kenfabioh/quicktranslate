using QuickTranslate.Core.Settings;
using QuickTranslate.Core.Translation;
using QuickTranslate.Core.Workflow;
using QuickTranslate.Tests.Helpers;

namespace QuickTranslate.Tests;

public class OutgoingWorkflowTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeForeground _fg = new();
    private readonly FakeDesktop _desktop;
    private readonly FakeNotifier _notifier = new();
    private readonly FakeConsent _consent = new();
    private readonly SettingsStore _settings;
    private readonly FakeEngine _engine;
    private readonly OutgoingTranslationWorkflow _workflow;

    public OutgoingWorkflowTests()
    {
        _desktop = new FakeDesktop(_fg) { FieldText = "Olá, tudo bem?" };
        _settings = new SettingsStore(_dir.File("settings.json"));
        _settings.Load();
        _settings.Current.Advanced.PasteDelayMs = 50;
        _settings.Current.Privacy.ConsentedEngines.Add("fake");
        _settings.Current.Engines = new() { new EngineEntry("fake", true) };

        _engine = new FakeEngine("fake", r => r.Text.Replace("Olá, tudo bem?", "Hello, how are you?"), external: true);
        _workflow = new OutgoingTranslationWorkflow(
            _fg, _desktop, _desktop, new TranslationService(new[] { _engine }), _settings, _consent, _notifier);
    }

    public void Dispose() => _dir.Dispose();

    [Fact]
    public async Task Replaces_the_field_text_with_the_translation_without_sending()
    {
        var result = await _workflow.RunAsync(sendAfter: false);

        Assert.Equal(WorkflowStatus.Success, result.Status);
        Assert.Equal("Hello, how are you?", _desktop.FieldText);
        Assert.Equal(0, _desktop.EnterCount);
    }

    [Fact]
    public async Task Translate_and_send_presses_enter_exactly_once()
    {
        var result = await _workflow.RunAsync(sendAfter: true);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, _desktop.EnterCount);
    }

    [Fact]
    public async Task Restores_the_original_clipboard_content()
    {
        _desktop.ClipboardText = "meu texto copiado antes";

        await _workflow.RunAsync(false);

        Assert.True(_desktop.Restored);
        Assert.Equal("meu texto copiado antes", _desktop.ClipboardText);
    }

    [Fact]
    public async Task Restores_the_clipboard_even_when_translation_fails()
    {
        _settings.Current.Engines = new() { new EngineEntry("ghost", true) };
        _desktop.ClipboardText = "antes";

        var result = await _workflow.RunAsync(false);

        Assert.Equal(WorkflowStatus.TranslationFailed, result.Status);
        Assert.Equal("antes", _desktop.ClipboardText);
        Assert.Equal("Olá, tudo bem?", _desktop.FieldText); // texto do usuário intacto
    }

    [Fact]
    public async Task Does_not_restore_clipboard_when_setting_is_off()
    {
        _settings.Current.Advanced.RestoreClipboard = false;
        await _workflow.RunAsync(false);
        Assert.False(_desktop.Restored);
    }

    [Fact]
    public async Task Temporary_clipboard_content_is_excluded_from_windows_history()
    {
        await _workflow.RunAsync(false);
        Assert.True(_desktop.LastSetExcludedFromHistory);
    }

    [Fact]
    public async Task Ignores_applications_that_are_not_allowed()
    {
        _fg.Current = new ForegroundWindowInfo(7, "notepad");

        var result = await _workflow.RunAsync(false);

        Assert.Equal(WorkflowStatus.AppNotAllowed, result.Status);
        Assert.Empty(_engine.Requests);
        Assert.False(_desktop.SelectAllActive);   // nenhuma tecla enviada
        Assert.Equal("Olá, tudo bem?", _desktop.FieldText);
    }

    [Theory]
    [InlineData("discord")]
    [InlineData("Discord.exe")]
    [InlineData("DiscordPTB")]
    public async Task Allowed_process_match_ignores_case_and_extension(string process)
    {
        _fg.Current = new ForegroundWindowInfo(1, process);
        Assert.True((await _workflow.RunAsync(false)).IsSuccess);
    }

    [Fact]
    public async Task Works_in_any_application_when_restriction_is_off()
    {
        _settings.Current.Apps.RestrictToApps = false;
        _fg.Current = new ForegroundWindowInfo(7, "notepad");
        Assert.True((await _workflow.RunAsync(false)).IsSuccess);
    }

    [Fact]
    public async Task Aborts_when_the_active_window_changes_during_translation()
    {
        var slow = new FakeEngine("fake", r =>
        {
            _fg.Current = new ForegroundWindowInfo(999, "Discord"); // usuário trocou de janela
            return "Hello";
        }, external: true);
        var wf = new OutgoingTranslationWorkflow(_fg, _desktop, _desktop, new TranslationService(new[] { slow }), _settings, _consent, _notifier);

        var result = await wf.RunAsync(true);

        Assert.Equal(WorkflowStatus.WindowChanged, result.Status);
        Assert.Equal("Olá, tudo bem?", _desktop.FieldText);
        Assert.Equal(0, _desktop.EnterCount);
        Assert.True(_desktop.Restored);
    }

    [Fact]
    public async Task Does_not_send_if_window_changes_after_paste()
    {
        _desktop.BeforePaste = () => _fg.Current = new ForegroundWindowInfo(555, "Discord");
        var result = await _workflow.RunAsync(true);
        Assert.Equal(WorkflowStatus.WindowChanged, result.Status);
        Assert.Equal(0, _desktop.EnterCount);
    }

    [Fact]
    public async Task Empty_field_reports_no_text_and_does_not_paste()
    {
        _desktop.FieldText = "   ";
        var result = await _workflow.RunAsync(false);
        Assert.Equal(WorkflowStatus.NoText, result.Status);
        Assert.Empty(_engine.Requests);
    }

    [Fact]
    public async Task Text_above_the_limit_is_rejected()
    {
        _settings.Current.Advanced.MaxTextLength = 100;
        _desktop.FieldText = new string('a', 101);
        var result = await _workflow.RunAsync(false);
        Assert.Equal(WorkflowStatus.TextTooLong, result.Status);
        Assert.Empty(_engine.Requests);
    }

    [Fact]
    public async Task Waits_for_modifier_keys_to_be_released()
    {
        _desktop.ModifiersReleased = false;
        var result = await _workflow.RunAsync(false);
        Assert.Equal(WorkflowStatus.ModifiersStillHeld, result.Status);
        Assert.False(_desktop.SelectAllActive);
    }

    [Fact]
    public async Task Prefer_selection_translates_only_the_selection_and_skips_select_all()
    {
        _settings.Current.Advanced.PreferSelection = true;
        _desktop.FieldText = "Antes. Olá, tudo bem? Depois.";
        _desktop.Selection = "Olá, tudo bem?";

        var result = await _workflow.RunAsync(false);

        Assert.True(result.IsSuccess);
        Assert.False(_desktop.SelectAllActive);
        Assert.Equal("Olá, tudo bem?", _engine.Requests.Single()); // só a seleção foi enviada ao motor
    }

    [Fact]
    public async Task Prefer_selection_falls_back_to_select_all_when_nothing_is_selected()
    {
        _settings.Current.Advanced.PreferSelection = true;
        _desktop.Selection = null;

        var result = await _workflow.RunAsync(false);

        Assert.True(result.IsSuccess);
        Assert.True(_desktop.SelectAllActive);
    }

    [Fact]
    public async Task Asks_for_consent_the_first_time_and_remembers_it()
    {
        _settings.Current.Privacy.ConsentedEngines.Clear();

        var first = await _workflow.RunAsync(false);
        Assert.True(first.IsSuccess);
        Assert.Equal(1, _consent.Asked);
        Assert.Contains("fake", _settings.Current.Privacy.ConsentedEngines);
        Assert.Contains("fake", new SettingsStore(_settings.FilePath).Load().Privacy.ConsentedEngines); // persistido

        _desktop.FieldText = "Olá, tudo bem?";
        _desktop.ResetKeys();
        var second = await _workflow.RunAsync(false);
        Assert.True(second.IsSuccess);
        Assert.Equal(1, _consent.Asked); // não pergunta de novo
    }

    [Fact]
    public async Task Denied_consent_sends_nothing_and_leaves_text_untouched()
    {
        _settings.Current.Privacy.ConsentedEngines.Clear();
        _consent.Answer = false;

        var result = await _workflow.RunAsync(false);

        Assert.Equal(WorkflowStatus.ConsentDenied, result.Status);
        Assert.Empty(_engine.Requests);
        Assert.Equal("Olá, tudo bem?", _desktop.FieldText);
        Assert.DoesNotContain("fake", _settings.Current.Privacy.ConsentedEngines);
    }

    [Fact]
    public async Task Only_one_translation_runs_at_a_time()
    {
        var gate = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        var blocking = new BlockingEngine(started, gate);
        var wf = new OutgoingTranslationWorkflow(_fg, _desktop, _desktop, new TranslationService(new[] { blocking }), _settings, _consent, _notifier);
        _settings.Current.Engines = new() { new EngineEntry("block", true) };

        var first = wf.RunAsync(false);
        await started.Task;
        var second = await wf.RunAsync(false);
        gate.SetResult();
        var firstResult = await first;

        Assert.Equal(WorkflowStatus.Busy, second.Status);
        Assert.True(firstResult.IsSuccess);
    }

    [Fact]
    public async Task Text_with_only_links_and_emojis_is_not_sent_to_any_engine()
    {
        _desktop.FieldText = "https://example.com 😀";
        var result = await _workflow.RunAsync(false);
        Assert.Equal(WorkflowStatus.NoText, result.Status);
        Assert.Empty(_engine.Requests);
    }

    [Fact]
    public async Task Protected_content_survives_the_whole_flow()
    {
        _desktop.FieldText = "Olá, tudo bem? https://example.com/x?a=1 <@123456789012345678>";
        var result = await _workflow.RunAsync(false);
        Assert.True(result.IsSuccess);
        Assert.Equal("Hello, how are you? https://example.com/x?a=1 <@123456789012345678>", _desktop.FieldText);
    }

    [Fact]
    public async Task Reports_progress_then_final_status_to_the_user()
    {
        await _workflow.RunAsync(false);
        Assert.Equal(NotificationKind.Progress, _notifier.Messages.First().Kind);
        Assert.Equal(NotificationKind.Success, _notifier.Messages.Last().Kind);
    }

    private sealed class BlockingEngine : ITranslationEngine
    {
        private readonly TaskCompletionSource _started;
        private readonly TaskCompletionSource _gate;
        public BlockingEngine(TaskCompletionSource started, TaskCompletionSource gate) { _started = started; _gate = gate; }
        public string Id => "block";
        public string DisplayName => "Block";
        public bool RequiresExternalService => false;
        public string PrivacyNote => "";
        public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken ct)
        {
            _started.TrySetResult();
            await _gate.Task;
            return new TranslationResult("Hello", Id);
        }
    }
}
