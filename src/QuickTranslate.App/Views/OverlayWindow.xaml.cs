using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using QuickTranslate.App.Interop;
using QuickTranslate.Core.Workflow;

namespace QuickTranslate.App.Views;

/// <summary>Aviso flutuante, sem foco e transparente a cliques: nunca rouba o foco do aplicativo de digitação.</summary>
public partial class OverlayWindow : Window
{
    private readonly DispatcherTimer _hideTimer = new();

    public OverlayWindow()
    {
        InitializeComponent();
        _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); Hide(); };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        style |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_TRANSPARENT;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(style));
    }

    public void ShowMessage(NotificationKind kind, string message)
    {
        (Glyph.Text, Glyph.Foreground, var seconds) = kind switch
        {
            NotificationKind.Progress => ("\uE895", Brush("#6CB6FF"), 20.0),
            NotificationKind.Success => ("\uE73E", Brush("#6BDB82"), 2.0),
            NotificationKind.Warning => ("\uE7BA", Brush("#FFC857"), 4.0),
            _ => ("\uEA39", Brush("#FF7B72"), 6.0),
        };
        Message.Text = message;

        UpdateLayout();
        var area = SystemParameters.WorkArea;
        Left = area.Left + (area.Width - ActualWidth) / 2;
        Top = area.Bottom - ActualHeight - 60;

        if (!IsVisible) Show();
        _hideTimer.Stop();
        _hideTimer.Interval = TimeSpan.FromSeconds(seconds);
        _hideTimer.Start();
    }

    private static Brush Brush(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
}
