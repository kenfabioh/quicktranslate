using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using QuickTranslate.App.Interop;
using QuickTranslate.Core.Settings;
using QuickTranslate.Core.Workflow;

namespace QuickTranslate.App.Views;

/// <summary>
/// Janela flutuante com a tradução de uma mensagem recebida. Não é ativada (WS_EX_NOACTIVATE): o foco
/// continua no aplicativo de origem, e o botão "Copiar" funciona mesmo assim.
/// </summary>
public partial class TranslationWindow : Window
{
    private readonly DispatcherTimer _copiedTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };

    public TranslationWindow()
    {
        InitializeComponent();
        _copiedTimer.Tick += (_, _) => { _copiedTimer.Stop(); CopyButton.Content = "Copiar tradução"; };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        style |= NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW;
        NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(style));
    }

    public void ShowTranslation(IncomingTranslation translation)
    {
        var header = "Tradução";
        if (!string.IsNullOrEmpty(translation.DetectedLanguage))
            header += $" de {LanguageCatalog.NameOf(translation.DetectedLanguage)}";
        if (!string.IsNullOrEmpty(translation.EngineName))
            header += $" · {translation.EngineName}";
        Header.Text = header;
        Body.Text = translation.Text;
        _copiedTimer.Stop();
        CopyButton.Content = "Copiar tradução";

        UpdateLayout();
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 8;
        Top = area.Bottom - ActualHeight - 8;

        if (!IsVisible) Show();
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(Body.Text);
            CopyButton.Content = "Copiado ✓";
            _copiedTimer.Stop();
            _copiedTimer.Start();
        }
        catch (COMException)
        {
            CopyButton.Content = "Área de transferência ocupada";
            _copiedTimer.Stop();
            _copiedTimer.Start();
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Hide();

    private void OnDragMove(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { } source && source is not System.Windows.Controls.Primitives.TextBoxBase
            && e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch (InvalidOperationException) { /* botão já solto */ }
        }
    }
}
