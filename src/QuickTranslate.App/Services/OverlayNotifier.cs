using System.Windows;
using QuickTranslate.App.Views;
using QuickTranslate.Core.Workflow;

namespace QuickTranslate.App.Services;

public sealed class OverlayNotifier : IUserNotifier
{
    private readonly Func<bool> _enabled;
    private OverlayWindow? _window;

    public OverlayNotifier(Func<bool> enabled)
    {
        _enabled = enabled;
    }

    public void Show(NotificationKind kind, string message)
    {
        // Erros e avisos sempre aparecem; progresso/sucesso respeitam a configuração.
        if (!_enabled() && kind is NotificationKind.Progress or NotificationKind.Success) return;

        Application.Current.Dispatcher.InvokeAsync(() =>
        {
            _window ??= new OverlayWindow();
            _window.ShowMessage(kind, message);
        });
    }
}
