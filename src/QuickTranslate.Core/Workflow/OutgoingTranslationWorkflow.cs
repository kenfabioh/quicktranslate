using QuickTranslate.Core.Diagnostics;
using QuickTranslate.Core.Settings;
using QuickTranslate.Core.Translation;

namespace QuickTranslate.Core.Workflow;

public enum WorkflowStatus
{
    Success,
    Busy,
    NoForegroundWindow,
    AppNotAllowed,
    ModifiersStillHeld,
    NoText,
    TextTooLong,
    ConsentDenied,
    WindowChanged,
    TranslationFailed,
    Cancelled,
    /// <summary>A origem foi detectada automaticamente e já é o idioma de destino.</summary>
    AlreadyInTarget,
}

public sealed record WorkflowResult(WorkflowStatus Status, string Message)
{
    public bool IsSuccess => Status == WorkflowStatus.Success;
}

/// <summary>
/// Fluxo "traduzir o que estou escrevendo": captura o texto do campo ativo (somente quando o usuário
/// aciona o atalho), traduz, confere se a janela continua a mesma e cola a tradução. A área de
/// transferência é restaurada ao final.
/// </summary>
public sealed class OutgoingTranslationWorkflow
{
    private readonly IForegroundWindowService _foreground;
    private readonly IClipboardService _clipboard;
    private readonly IKeyboardInput _keyboard;
    private readonly TranslationService _translator;
    private readonly SettingsStore _settings;
    private readonly IConsentPrompt _consent;
    private readonly IUserNotifier _notifier;
    private readonly ILog _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public OutgoingTranslationWorkflow(
        IForegroundWindowService foreground,
        IClipboardService clipboard,
        IKeyboardInput keyboard,
        TranslationService translator,
        SettingsStore settings,
        IConsentPrompt consent,
        IUserNotifier notifier,
        ILog? log = null)
    {
        _foreground = foreground;
        _clipboard = clipboard;
        _keyboard = keyboard;
        _translator = translator;
        _settings = settings;
        _consent = consent;
        _notifier = notifier;
        _log = log ?? NullLog.Instance;
    }

    /// <param name="sendAfter">Se verdadeiro, pressiona Enter após colar (ação explícita "traduzir e enviar").</param>
    public async Task<WorkflowResult> RunAsync(bool sendAfter, CancellationToken ct = default)
    {
        if (!await _gate.WaitAsync(0, ct).ConfigureAwait(false))
            return new WorkflowResult(WorkflowStatus.Busy, "Já existe uma tradução em andamento.");

        try
        {
            return await RunCoreAsync(sendAfter, ct).ConfigureAwait(false);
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

    private async Task<WorkflowResult> RunCoreAsync(bool sendAfter, CancellationToken ct)
    {
        var settings = _settings.Current;

        var target = _foreground.GetForeground();
        if (target == null)
            return Report(new WorkflowResult(WorkflowStatus.NoForegroundWindow, "Nenhuma janela ativa encontrada."), NotificationKind.Warning);

        if (settings.Apps.RestrictToApps && !IsAllowed(settings, target.ProcessName))
        {
            // Sem aviso intrusivo: o atalho global pode ser usado por engano em outro aplicativo.
            _log.Info($"Atalho ignorado: aplicativo não permitido ({target.ProcessName}).");
            return Report(new WorkflowResult(WorkflowStatus.AppNotAllowed,
                $"\"{target.ProcessName}\" não está na lista de aplicativos permitidos."), NotificationKind.Warning);
        }

        if (!await _keyboard.WaitForModifiersReleasedAsync(2000, ct).ConfigureAwait(false))
            return Report(new WorkflowResult(WorkflowStatus.ModifiersStillHeld, "Solte as teclas do atalho e tente novamente."), NotificationKind.Warning);

        _log.Info($"Atalho acionado em \"{target.ProcessName}\"; capturando texto.");
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var snapshot = await _clipboard.CaptureAsync().ConfigureAwait(false);
        _log.Info($"Área de transferência salva em {stopwatch.ElapsedMilliseconds} ms.");
        try
        {
            _notifier.Show(NotificationKind.Progress, "Traduzindo…");

            var text = await CaptureTextAsync(settings, ct).ConfigureAwait(false);
            _log.Info($"Texto capturado: {text?.Length ?? 0} car. (total {stopwatch.ElapsedMilliseconds} ms).");
            if (string.IsNullOrWhiteSpace(text))
                return Report(new WorkflowResult(WorkflowStatus.NoText, "Não há texto para traduzir."), NotificationKind.Warning);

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

            var options = BuildOptions(settings, false, target.ProcessName);
            if (options.Source == LanguageCatalog.Auto && LanguageCatalog.SameLanguage(outcome.DetectedSourceLanguage, options.Target))
                return Report(new WorkflowResult(WorkflowStatus.AlreadyInTarget,
                    $"O texto já está em {LanguageCatalog.NameOf(options.Target)}. Nada foi alterado."), NotificationKind.Warning);

            if (outcome.NothingToTranslate)
                return Report(new WorkflowResult(WorkflowStatus.NoText, "O texto só contém trechos que não são traduzidos (links, códigos, emojis...)."), NotificationKind.Warning);

            // Segurança: só substitui se a janela original ainda estiver ativa.
            var now = _foreground.GetForeground();
            if (now == null || now.Handle != target.Handle)
                return Report(new WorkflowResult(WorkflowStatus.WindowChanged,
                    "A janela ativa mudou durante a tradução. O texto não foi substituído."), NotificationKind.Warning);

            await _clipboard.SetTextAsync(outcome.Text, excludeFromHistory: true).ConfigureAwait(false);
            _keyboard.SendPaste();
            await Task.Delay(settings.Advanced.PasteDelayMs, CancellationToken.None).ConfigureAwait(false);

            if (sendAfter)
            {
                var beforeSend = _foreground.GetForeground();
                if (beforeSend == null || beforeSend.Handle != target.Handle)
                    return Report(new WorkflowResult(WorkflowStatus.WindowChanged,
                        "A janela ativa mudou antes do envio. A mensagem não foi enviada."), NotificationKind.Warning);
                _keyboard.SendEnter();
            }

            return Report(new WorkflowResult(WorkflowStatus.Success,
                sendAfter ? "Traduzido e enviado." : "Traduzido. Revise e envie."), NotificationKind.Success);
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

    private async Task<string?> CaptureTextAsync(AppSettings settings, CancellationToken ct)
    {
        var sentinel = "QT-SENTINEL-" + Guid.NewGuid().ToString("N");
        await _clipboard.SetTextAsync(sentinel, excludeFromHistory: true).ConfigureAwait(false);

        if (settings.Advanced.PreferSelection)
        {
            _keyboard.SendCopy();
            var selected = await _clipboard.WaitForTextOtherThanAsync(sentinel, settings.Advanced.CopyTimeoutMs / 2, ct).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(selected)) return selected;
        }

        _keyboard.SendSelectAll();
        await Task.Delay(40, ct).ConfigureAwait(false);
        _keyboard.SendCopy();
        return await _clipboard.WaitForTextOtherThanAsync(sentinel, settings.Advanced.CopyTimeoutMs, ct).ConfigureAwait(false);
    }

    private async Task<TranslationOutcome> TranslateWithConsentAsync(string text, AppSettings settings, string processName, CancellationToken ct)
    {
        try
        {
            return await _translator.TranslateAsync(text, BuildOptions(settings, false, processName), ct).ConfigureAwait(false);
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

            return await _translator.TranslateAsync(text, BuildOptions(settings, false, processName), ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Monta as opções de tradução. O perfil do aplicativo (se houver) substitui idiomas e dá prioridade a um motor;
    /// os demais motores habilitados continuam como fallback.
    /// </summary>
    public static TranslateOptions BuildOptions(AppSettings settings, bool incoming = false, string? processName = null)
    {
        var profile = settings.ProfileFor(processName);
        var source = incoming ? LanguageCatalog.Auto : Pick(profile?.OutgoingSource, settings.Languages.OutgoingSource);
        var target = incoming
            ? Pick(profile?.IncomingTarget, settings.Languages.IncomingTarget)
            : Pick(profile?.OutgoingTarget, settings.Languages.OutgoingTarget);

        var engines = settings.Engines.Where(e => e.Enabled).Select(e => e.Id).ToList();
        var preferred = profile?.PreferredEngine;
        if (!string.IsNullOrWhiteSpace(preferred))
        {
            // O motor preferido vai primeiro, mesmo que não esteja habilitado globalmente.
            engines.RemoveAll(id => id.Equals(preferred, StringComparison.OrdinalIgnoreCase));
            engines.Insert(0, preferred);
        }

        return new TranslateOptions(
            source, target, engines,
            id => settings.Privacy.ConsentedEngines.Contains(id, StringComparer.OrdinalIgnoreCase),
            settings.Glossary.ProtectedTerms.ToList(),
            settings.Glossary.Entries.ToList());
    }

    private static string Pick(string? profileValue, string global) =>
        string.IsNullOrWhiteSpace(profileValue) ? global : profileValue;

    private static bool IsAllowed(AppSettings settings, string processName) =>
        settings.Apps.AllowedProcesses.Contains(AppSettings.NormalizeProcessName(processName), StringComparer.OrdinalIgnoreCase);

    private WorkflowResult Report(WorkflowResult result, NotificationKind kind)
    {
        _log.Info($"Fluxo de tradução finalizado: {result.Status}");
        _notifier.Show(kind, result.Message);
        return result;
    }
}
