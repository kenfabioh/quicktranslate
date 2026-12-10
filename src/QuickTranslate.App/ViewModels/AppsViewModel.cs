using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickTranslate.App.Services;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.App.ViewModels;

public sealed partial class AppsViewModel : PageViewModel
{
    private readonly WindowsForegroundService _foreground = new();

    public AppsViewModel(SettingsService settings) : base("Aplicativos", "", settings)
    {
        foreach (var p in settings.Current.Apps.AllowedProcesses) Processes.Add(p);
    }

    public ObservableCollection<string> Processes { get; } = new();

    /// <summary>Sugestões de aplicativos de mensagem (compatibilidade futura).</summary>
    public IReadOnlyList<string> Suggestions { get; } = new[]
    {
        "Discord", "DiscordPTB", "DiscordCanary", "Telegram", "WhatsApp", "ms-teams", "Teams", "chrome", "msedge", "firefox",
    };

    public bool RestrictToApps
    {
        get => Settings.Current.Apps.RestrictToApps;
        set
        {
            if (SetSetting(() => Settings.Current.Apps.RestrictToApps, v => Settings.Current.Apps.RestrictToApps = v, value))
                OnPropertyChanged(nameof(ListEnabled));
        }
    }

    public bool ListEnabled => RestrictToApps;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private string _newProcess = string.Empty;

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _isCapturing;

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        var name = AppSettings.NormalizeProcessName(NewProcess);
        NewProcess = string.Empty;
        AddProcess(name);
    }

    private bool CanAdd() => !string.IsNullOrWhiteSpace(NewProcess);

    [RelayCommand]
    private void Remove(string? name)
    {
        if (name == null) return;
        Processes.Remove(name);
        Persist();
    }

    /// <summary>Aguarda 4 segundos para o usuário trazer o aplicativo desejado para frente e o adiciona à lista.</summary>
    [RelayCommand]
    private async Task CaptureForegroundAsync()
    {
        IsCapturing = true;
        try
        {
            for (var i = 4; i > 0; i--)
            {
                Message = $"Clique no aplicativo desejado… capturando em {i} s";
                await Task.Delay(1000);
            }

            var info = _foreground.GetForeground();
            if (info == null) Message = "Não foi possível identificar o aplicativo ativo.";
            else if (WindowsForegroundService.IsOwnProcess(info)) Message = "O QuickTranslate estava em primeiro plano. Tente de novo trazendo outro aplicativo para a frente.";
            else AddProcess(AppSettings.NormalizeProcessName(info.ProcessName));
        }
        finally
        {
            IsCapturing = false;
        }
    }

    private void AddProcess(string name)
    {
        if (name.Length == 0) return;
        if (Processes.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            Message = $"\"{name}\" já está na lista.";
            return;
        }

        Processes.Add(name);
        Message = $"\"{name}\" adicionado.";
        Persist();
    }

    private void Persist()
    {
        Settings.Current.Apps.AllowedProcesses = Processes.ToList();
        Settings.NotifyChanged();
    }
}
