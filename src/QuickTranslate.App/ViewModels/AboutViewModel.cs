using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickTranslate.App.Services;
using QuickTranslate.Core.Settings;
using QuickTranslate.Core.Updates;

namespace QuickTranslate.App.ViewModels;

public sealed partial class AboutViewModel : PageViewModel
{
    private readonly UpdateChecker _updates;
    private UpdateManifest? _manifest;

    public AboutViewModel(SettingsService settings, UpdateChecker updates) : base("Sobre", "", settings)
    {
        _updates = updates;
    }

    /// <summary>Endereço (HTTPS) do manifesto de atualizações. Vazio = desativado.</summary>
    public string FeedUrl
    {
        get => Settings.Current.Updates.FeedUrl;
        set => SetSetting(() => Settings.Current.Updates.FeedUrl, v => Settings.Current.Updates.FeedUrl = v, value?.Trim() ?? string.Empty);
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand), nameof(DownloadCommand))]
    private bool _isBusy;

    [ObservableProperty]
    private string? _updateMessage;

    [ObservableProperty]
    private double _downloadProgress;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenInstallerCommand))]
    private string? _installerPath;

    public bool CanDownloadUpdate => _manifest != null && InstallerPath == null;

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task CheckAsync()
    {
        IsBusy = true;
        InstallerPath = null;
        _manifest = null;
        UpdateMessage = "Verificando…";
        try
        {
            var result = await _updates.CheckAsync(Version, CancellationToken.None);
            UpdateMessage = result.Message + (result.Status == UpdateStatus.Available && result.Manifest?.Notes is { Length: > 0 } n ? $" {n}" : "");
            if (result.Status == UpdateStatus.Available) _manifest = result.Manifest;
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanDownloadUpdate));
            DownloadCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadAsync()
    {
        if (_manifest == null) return;
        IsBusy = true;
        DownloadProgress = 0;
        UpdateMessage = "Baixando e conferindo o hash SHA-256…";
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "QuickTranslate", "updates");
            InstallerPath = await _updates.DownloadAsync(_manifest, dir, new Progress<double>(p => DownloadProgress = p), CancellationToken.None);
            UpdateMessage = "Download concluído e hash conferido. Feche o QuickTranslate e execute o instalador.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or HttpRequestException or IOException or OperationCanceledException)
        {
            UpdateMessage = "Falha no download: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanDownloadUpdate));
        }
    }

    private bool NotBusy() => !IsBusy;
    private bool CanDownload() => !IsBusy && _manifest != null && InstallerPath == null;

    /// <summary>Abre o instalador baixado (somente por clique do usuário).</summary>
    [RelayCommand(CanExecute = nameof(HasInstaller))]
    private void OpenInstaller()
    {
        if (InstallerPath == null || !File.Exists(InstallerPath)) return;
        Process.Start(new ProcessStartInfo(InstallerPath) { UseShellExecute = true });
    }

    private bool HasInstaller() => InstallerPath != null;

    public string Version
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
            var plus = v.IndexOf('+');
            return plus >= 0 ? v[..plus] : v;
        }
    }

    public string Runtime => System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
    public string SettingsPath => SettingsStore.DefaultPath;
    public string LogPath => Path.Combine(SettingsStore.DefaultDirectory, "quicktranslate.log");
    public string License => "Licença MIT";
}
