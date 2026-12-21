using System.ComponentModel;
using System.Windows;
using QuickTranslate.App.ViewModels;

namespace QuickTranslate.App;

public partial class MainWindow : Window
{
    private readonly Func<bool> _closeToTray;

    public MainWindow(MainViewModel viewModel, Func<bool> closeToTray)
    {
        InitializeComponent();
        DataContext = viewModel;
        _closeToTray = closeToTray;
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) Services.MemoryTrimmer.Schedule();
        };
    }

    /// <summary>Quando verdadeiro, fechar a janela encerra o aplicativo de fato.</summary>
    public bool ExitRequested { get; set; }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!ExitRequested && _closeToTray())
        {
            e.Cancel = true;
            Hide();
        }

        base.OnClosing(e);
    }
}
