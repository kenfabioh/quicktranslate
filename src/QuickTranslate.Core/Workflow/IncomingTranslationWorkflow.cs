using QuickTranslate.Core.Diagnostics;
using QuickTranslate.Core.Settings;
using QuickTranslate.Core.Translation;

namespace QuickTranslate.Core.Workflow;

/// <summary>
/// Fluxo "traduzir a mensagem que recebi": lê a seleção atual (Ctrl+C) quando o usuário aciona o atalho;
/// se não houver seleção, usa o texto que o usuário já copiou. Traduz para o idioma configurado e mostra o
/// resultado em uma janela flutuante. Nunca escreve no aplicativo de origem nem envia nada.
/// </summary>
public sealed class IncomingTranslationWorkflow
{
    private readonly IForegroundWindowService _foreground;
    private readonly IClipboardService _clipboard;
    private readonly IKeyboardInput _keyboard;
    private readonly TranslationService _translator;
    private readonly SettingsStore _settings;
    private readonly IConsentPrompt _consent;
    private readonly IUserNotifier _notifier;
    private readonly ITranslationPresenter _presenter;
    private readonly ILog _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public IncomingTranslationWorkflow(
        IForegroundWindowService foreground,
        IClipboardService clipboard,
        IKeyboardInput keyboard,
        TranslationService translator,
        SettingsStore settings,
        IConsentPrompt consent,
        IUserNotifier notifier,
        ITranslationPresenter presenter,
        ILog? log = null)
    {
        _foreground = foreground;
        _clipboard = clipboard;
        _keyboard = keyboard;
        _translator = translator;
        _settings = settings;
        _consent = consent;
        _notifier = notifier;
        _presenter = presenter;
        _log = log ?? NullLog.Instance;
    }

    public async Task<WorkflowResult> RunAsync(CancellationToken ct = default)
    {
        if (!await _gate.WaitAsync(0, ct).ConfigureAwait(false))
            return new WorkflowResult(WorkflowStatus.Busy, "Já existe uma tradução em andamento.");

        try
        {
            return await RunCoreAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return Report(new WorkflowResult(WorkflowStatus.Cancelled, "Tradução cancelada."), NotificationKind.Warning);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<WorkflowResult> RunCoreAsync(CancellationToken ct)
    {
        var settings = _settings.Current;

        var target = _foreground.GetForeground();
        if (target == null)
            return Report(new WorkflowResult(WorkflowStatus.NoForegroundWindow, "Nenhuma janela ativa encontrada."), NotificationKind.Warning);

        if (settings.Apps.RestrictToApps &&
            !settings.Apps.AllowedProcesses.Contains(AppSettings.NormalizeProcessName(target.ProcessName), StringComparer.OrdinalIgnoreCase))
        {
            _log.Info($"Atalho de mensagem recebida ignorado: aplicativo não permitido ({target.ProcessName}).");
            return Report(new WorkflowResult(WorkflowStatus.AppNotAllowed,
                $"\"{target.ProcessName}\" não está na lista de aplicativos permitidos."), NotificationKind.Warning);
        }

        if (!await _keyboard.WaitForModifiersReleasedAsync(2000, ct).ConfigureAwait(false))
            return Report(new WorkflowResult(WorkflowStatus.ModifiersStillHeld, "Solte as teclas do atalho e tente novamente."), NotificationKind.Warning);

        _log.Info($"Atalho de mensagem recebida acionado em \"{target.ProcessName}\".");
        var previousText = await _clipboard.GetTextAsync().ConfigureAwait(false);
        var snapshot = await _clipboard.CaptureAsync().ConfigureAwait(false);
        try
        {
            _notifier.Show(NotificationKind.Progress, "Traduzindo mensagem recebida…");

            var text = await CaptureSelectionAsync(settings, ct).ConfigureAwait(false);
            var source = "seleção";
            if (string.IsNullOrWhiteSpace(text))
            {
                text = previousText;
                source = "área de transferência";
            }

            _log.Info($"Texto para tradução ({source}): {text?.Length ?? 0} car.");
            if (string.IsNullOrWhiteSpace(text))
                return Report(new WorkflowResult(WorkflowStatus.NoText,
                    "Selecione a mensagem recebida (ou copie-a) e tente novamente."), NotificationKind.Warning);

            if (text.Length > settings.Advanced.MaxTextLength)
                return Report(new WorkflowResult(WorkflowStatus.TextTooLong,
                    $"O texto tem {text.Length} caracteres; o limite é {settings.Advanced.MaxTextLength}."), NotificationKind.Warning);

            TranslationOutcome outcome;
            try
            {
                outcome = await TranslateWithConsentAsync(text, settings, target.ProcessName, ct).ConfigureAwait(false);
            }
            catch (ConsentRequiredException)
            {
                return Report(new WorkflowResult(WorkflowStatus.ConsentDenied,
                    "Envio de texto não autorizado. Nada foi traduzido."), NotificationKind.Warning);
            }
            catch (Exception ex) when (ex is NoEngineAvailableException or AllEnginesFailedException)
            {
                return Report(new WorkflowResult(WorkflowStatus.TranslationFailed, ex.Message), NotificationKind.Error);
            }

            if (outcome.NothingToTranslate)
                return Report(new WorkflowResult(WorkflowStatus.NoText,
                    "O texto só contém trechos que não são traduzidos (links, códigos, emojis...)."), NotificationKind.Warning);

            var incomingTarget = OutgoingTranslationWorkflow.BuildOptions(settings, incoming: true, processName: target.ProcessName).Target;
            if (LanguageCatalog.SameLanguage(outcome.DetectedSourceLanguage, incomingTarget))
                return Report(new WorkflowResult(WorkflowStatus.AlreadyInTarget,
                    $"A mensagem já está em {LanguageCatalog.NameOf(incomingTarget)}."), NotificationKind.Warning);

            var engineName = outcome.EngineId != null ? _translator.Find(outcome.EngineId)?.DisplayName ?? outcome.EngineId : "";
            _presenter.Show(new IncomingTranslation(outcome.Text, engineName, outcome.DetectedSourceLanguage));
            return Report(new WorkflowResult(WorkflowStatus.Success, "Tradução pronta."), NotificationKind.Success);
        }
        finally
        {
            if (settings.Advanced.RestoreClipboard)
            {
                try
                {
                    await _clipboard.RestoreAsync(snapshot).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _log.Warn("Não foi possível restaurar a área de transferência: " + ex.GetType().Name);
                }
            }
        }
    }

    private async Task<string?> CaptureSelectionAsync(AppSettings settings, CancellationToken ct)
    {
        var sentinel = "QT-SENTINEL-" + Guid.NewGuid().ToString("N");
        await _clipboard.SetTextAsync(sentinel, excludeFromHistory: true).ConfigureAwait(false);
        _keyboard.SendCopy();
        return await _clipboard.WaitForTextOtherThanAsync(sentinel, Math.Min(settings.Advanced.CopyTimeoutMs, 500), ct).ConfigureAwait(false);
    }

    private async Task<TranslationOutcome> TranslateWithConsentAsync(string text, AppSettings settings, string processName, CancellationToken ct)
    {
        try
        {
            return await _translator.TranslateAsync(text, OutgoingTranslationWorkflow.BuildOptions(settings, incoming: true, processName: processName), ct).ConfigureAwait(false);
        }
        catch (ConsentRequiredException consent)
        {
            _log.Info($"Consentimento necessário para o motor {consent.EngineId}; perguntando ao usuário.");
            if (!await _consent.AskAsync(consent.EngineDisplayName, consent.PrivacyNote).ConfigureAwait(false))
                throw;

            if (!settings.Privacy.ConsentedEngines.Contains(consent.EngineId, StringComparer.OrdinalIgnoreCase))
                settings.Privacy.ConsentedEngines.Add(consent.EngineId);
            _settings.Save();
            _log.Info($"Consentimento concedido para o motor {consent.EngineId}.");

            return await _translator.TranslateAsync(text, OutgoingTranslationWorkflow.BuildOptions(settings, incoming: true, processName: processName), ct).ConfigureAwait(false);
        }
    }

    private WorkflowResult Report(WorkflowResult result, NotificationKind kind)
    {
        _log.Info($"Fluxo de mensagem recebida finalizado: {result.Status}");
        _notifier.Show(kind, result.Message);
        return result;
    }
}
