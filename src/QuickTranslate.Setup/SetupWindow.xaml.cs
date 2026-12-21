using System.Diagnostics;
using System.IO;
using System.Windows;
using QuickTranslate.Core.Installation;

namespace QuickTranslate.Setup;

public partial class SetupWindow : Window
{
    private readonly SetupArguments _args;
    private bool _done;

    internal SetupWindow(SetupArguments args)
    {
        InitializeComponent();
        _args = args;

        if (args.Uninstall)
        {
            TitleText.Text = "Desinstalar o QuickTranslate";
            SubtitleText.Text = $"Versão {SetupRunner.Version}. O aplicativo precisa estar fechado.";
            InstallOptions.Visibility = Visibility.Collapsed;
            UninstallOptions.Visibility = Visibility.Visible;
            PrimaryButton.Content = "Desinstalar";
            Title = "QuickTranslate — Desinstalação";
        }
        else
        {
            TitleText.Text = "Instalar o QuickTranslate";
            SubtitleText.Text = $"Versão {SetupRunner.Version} — tradução por atalho global para o Discord.";
            DirectoryBox.Text = args.InstallDirectory;
            DesktopCheck.IsChecked = args.DesktopShortcut;
            if (!SetupRunner.HasPayload)
            {
                StatusText.Text = "Este Setup.exe não contém o pacote do aplicativo.";
                PrimaryButton.IsEnabled = false;
            }
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnPrimary(object sender, RoutedEventArgs e)
    {
        if (_done)
        {
            if (!_args.Uninstall && LaunchCheck.IsChecked == true) LaunchApp();
            Close();
            return;
        }

        PrimaryButton.IsEnabled = false;
        StatusText.Text = _args.Uninstall ? "Removendo…" : "Instalando…";
        try
        {
            if (_args.Uninstall)
            {
                SetupRunner.Uninstall(_args with { InstallDirectory = SetupRunner.CurrentInstallDirectory() }, RemoveDataCheck.IsChecked == true);
                StatusText.Text = "QuickTranslate removido.";
            }
            else
            {
                SetupRunner.Install(_args with { InstallDirectory = DirectoryBox.Text.Trim(), DesktopShortcut = DesktopCheck.IsChecked == true });
                StatusText.Text = "Instalação concluída.";
            }

            _done = true;
            PrimaryButton.Content = "Concluir";
            PrimaryButton.IsEnabled = true;
            CloseButton.Visibility = Visibility.Collapsed;
        }
        catch (InstallException ex)
        {
            StatusText.Text = ex.Message;
            PrimaryButton.IsEnabled = true;
        }
    }

    private void LaunchApp()
    {
        var exe = Path.Combine(DirectoryBox.Text.Trim(), InstallEngine.AppExecutable);
        if (File.Exists(exe)) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
    }
}
