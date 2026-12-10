using QuickTranslate.Core.Diagnostics;

namespace QuickTranslate.App.Services;

/// <summary>Liga/desliga o log conforme a configuração de privacidade, sem reiniciar o app.</summary>
public sealed class SwitchableLog : ILog
{
    private readonly ILog _inner;
    private readonly Func<bool> _enabled;

    public SwitchableLog(ILog inner, Func<bool> enabled)
    {
        _inner = inner;
        _enabled = enabled;
    }

    public void Info(string message) { if (_enabled()) _inner.Info(message); }
    public void Warn(string message) { if (_enabled()) _inner.Warn(message); }
    public void Error(string message, Exception? exception = null) { if (_enabled()) _inner.Error(message, exception); }
}
