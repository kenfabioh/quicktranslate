namespace QuickTranslate.Core.Workflow;

public sealed record ForegroundWindowInfo(long Handle, string ProcessName);

/// <summary>Consulta a janela em primeiro plano.</summary>
public interface IForegroundWindowService
{
    ForegroundWindowInfo? GetForeground();
}

/// <summary>Cópia do conteúdo da área de transferência, para restauração posterior.</summary>
public interface IClipboardSnapshot
{
}

public interface IClipboardService
{
    Task<IClipboardSnapshot> CaptureAsync();
    Task RestoreAsync(IClipboardSnapshot snapshot);

    /// <summary>Define texto na área de transferência; <paramref name="excludeFromHistory"/> impede histórico/nuvem do Windows.</summary>
    Task SetTextAsync(string text, bool excludeFromHistory);

    /// <summary>Texto atual da área de transferência (null se não houver texto). Só deve ser chamado por ação explícita do usuário.</summary>
    Task<string?> GetTextAsync();

    /// <summary>Aguarda o texto da área de transferência ser diferente de <paramref name="sentinel"/>. Retorna null se esgotar o tempo.</summary>
    Task<string?> WaitForTextOtherThanAsync(string sentinel, int timeoutMs, CancellationToken ct);
}

/// <summary>Envia teclas ao aplicativo em primeiro plano (somente por ação explícita do usuário).</summary>
public interface IKeyboardInput
{
    /// <summary>Aguarda o usuário soltar Ctrl/Alt/Shift/Win. False se esgotar o tempo.</summary>
    Task<bool> WaitForModifiersReleasedAsync(int timeoutMs, CancellationToken ct);

    void SendSelectAll();
    void SendCopy();
    void SendPaste();
    void SendEnter();
}

public enum NotificationKind
{
    Progress,
    Success,
    Warning,
    Error,
}

public interface IUserNotifier
{
    void Show(NotificationKind kind, string message);
}

/// <summary>Pergunta ao usuário se autoriza o envio de texto a um serviço externo.</summary>
public interface IConsentPrompt
{
    Task<bool> AskAsync(string engineDisplayName, string privacyNote);
}

/// <summary>Tradução de uma mensagem recebida, pronta para ser exibida ao usuário.</summary>
public sealed record IncomingTranslation(string Text, string EngineName, string? DetectedLanguage);

/// <summary>Exibe a tradução de mensagens recebidas (janela flutuante que não rouba o foco).</summary>
public interface ITranslationPresenter
{
    void Show(IncomingTranslation translation);
}
