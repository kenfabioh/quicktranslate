using QuickTranslate.Core.Diagnostics;
using QuickTranslate.Core.Translation;
using QuickTranslate.Core.Workflow;

namespace QuickTranslate.Tests.Helpers;

internal sealed class FakeEngine : ITranslationEngine
{
    private readonly Func<TranslationRequest, string> _translate;
    private readonly string? _detected;

    public FakeEngine(string id, Func<TranslationRequest, string> translate, bool external = false, string? detected = "pt")
    {
        Id = id;
        DisplayName = "Fake " + id;
        RequiresExternalService = external;
        _translate = translate;
        _detected = detected;
    }

    public string Id { get; }
    public string DisplayName { get; }
    public bool RequiresExternalService { get; }
    public string PrivacyNote => "nota";
    public List<string> Requests { get; } = new();

    public Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request.Text);
        return Task.FromResult(new TranslationResult(_translate(request), Id, _detected));
    }
}

internal sealed class ThrowingEngine : ITranslationEngine
{
    public ThrowingEngine(string id) { Id = id; }
    public string Id { get; }
    public string DisplayName => "Throwing " + Id;
    public bool RequiresExternalService => false;
    public string PrivacyNote => "";
    public int Calls { get; private set; }

    public Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
    {
        Calls++;
        throw new TranslationException(Id, "falha simulada", isTransient: true);
    }
}

internal sealed class SpyLog : ILog
{
    public List<string> Lines { get; } = new();
    public void Info(string message) => Lines.Add(message);
    public void Warn(string message) => Lines.Add(message);
    public void Error(string message, Exception? exception = null) => Lines.Add(message + exception?.Message);
}

internal sealed class StubHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
    public List<(string Url, string Body)> Calls { get; } = new();

    public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) { _responder = responder; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Calls.Add((request.RequestUri!.ToString(), body));
        return _responder(request);
    }
}

// ---- Fakes do fluxo ----------------------------------------------------------------------------

internal sealed class FakeForeground : IForegroundWindowService
{
    public ForegroundWindowInfo? Current { get; set; } = new(100, "Discord");
    public ForegroundWindowInfo? GetForeground() => Current;
}

internal sealed class FakeSnapshot : IClipboardSnapshot
{
    public string? Text { get; init; }
}

/// <summary>Simula a área de transferência e o campo de texto do aplicativo alvo.</summary>
internal sealed class FakeDesktop : IClipboardService, IKeyboardInput
{
    private readonly FakeForeground _fg;

    public FakeDesktop(FakeForeground fg) { _fg = fg; }

    public string? ClipboardText { get; set; } = "conteúdo original do usuário";
    public string FieldText { get; set; } = "";
    public string? Selection { get; set; }
    public bool SelectAllActive { get; private set; }
    public int EnterCount { get; private set; }
    public bool ModifiersReleased { get; set; } = true;
    public string? RestoredText { get; private set; }
    public bool Restored { get; private set; }
    public bool LastSetExcludedFromHistory { get; private set; }
    public Action? BeforePaste { get; set; }

    // IClipboardService
    public Task<IClipboardSnapshot> CaptureAsync() => Task.FromResult<IClipboardSnapshot>(new FakeSnapshot { Text = ClipboardText });

    public Task RestoreAsync(IClipboardSnapshot snapshot)
    {
        Restored = true;
        RestoredText = ((FakeSnapshot)snapshot).Text;
        ClipboardText = RestoredText;
        return Task.CompletedTask;
    }

    public Task SetTextAsync(string text, bool excludeFromHistory)
    {
        ClipboardText = text;
        LastSetExcludedFromHistory = excludeFromHistory;
        return Task.CompletedTask;
    }

    public Task<string?> GetTextAsync() => Task.FromResult(ClipboardText);

    public Task<string?> WaitForTextOtherThanAsync(string sentinel, int timeoutMs, CancellationToken ct) =>
        Task.FromResult(ClipboardText != sentinel ? ClipboardText : null);

    // IKeyboardInput
    public Task<bool> WaitForModifiersReleasedAsync(int timeoutMs, CancellationToken ct) => Task.FromResult(ModifiersReleased);

    public void SendSelectAll() => SelectAllActive = true;

    public void SendCopy()
    {
        if (SelectAllActive) ClipboardText = FieldText;
        else if (Selection != null) ClipboardText = Selection;
        // Sem seleção e sem select-all: Ctrl+C não altera a área de transferência.
    }

    public void SendPaste()
    {
        BeforePaste?.Invoke();
        FieldText = ClipboardText ?? "";
    }

    public void SendEnter() => EnterCount++;

    public void ResetKeys() => SelectAllActive = false;
}

internal sealed class FakeNotifier : IUserNotifier
{
    public List<(NotificationKind Kind, string Message)> Messages { get; } = new();
    public void Show(NotificationKind kind, string message) => Messages.Add((kind, message));
}

internal sealed class FakeConsent : IConsentPrompt
{
    public bool Answer { get; set; } = true;
    public int Asked { get; private set; }
    public Task<bool> AskAsync(string engineDisplayName, string privacyNote)
    {
        Asked++;
        return Task.FromResult(Answer);
    }
}

internal sealed class FakePresenter : ITranslationPresenter
{
    public List<IncomingTranslation> Shown { get; } = new();
    public void Show(IncomingTranslation translation) => Shown.Add(translation);
}
