using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickTranslate.App.Services;
using QuickTranslate.Core.Settings;
using QuickTranslate.Core.Translation;

namespace QuickTranslate.App.ViewModels;

public sealed partial class AppsViewModel : PageViewModel
{
    private readonly WindowsForegroundService _foreground = new();

    private static readonly LanguageInfo DefaultLanguage = new("", "Padrão (configuração global)");

    public AppsViewModel(SettingsService settings, TranslationService translator) : base("Aplicativos", "", settings)
    {
        foreach (var p in settings.Current.Apps.AllowedProcesses) Processes.Add(p);

        SourceOptions = new[] { DefaultLanguage }.Concat(LanguageCatalog.Sources).ToList();
        TargetOptions = new[] { DefaultLanguage }.Concat(LanguageCatalog.Targets).ToList();
        EngineOptions = new[] { new EngineOption("", "Padrão (ordem global)") }
            .Concat(translator.Engines.Select(e => new EngineOption(e.Id, e.DisplayName))).ToList();
        foreach (var profile in settings.Current.Apps.Profiles) Profiles.Add(new ProfileItemViewModel(this, profile));
    }

    public sealed record EngineOption(string Id, string Name)
    {
        public override string ToString() => Name;
    }

    public IReadOnlyList<LanguageInfo> SourceOptions { get; }
    public IReadOnlyList<LanguageInfo> TargetOptions { get; }
    public IReadOnlyList<EngineOption> EngineOptions { get; }
    public ObservableCollection<ProfileItemViewModel> Profiles { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddProfileCommand))]
    private string? _newProfileProcess;

    [RelayCommand(CanExecute = nameof(CanAddProfile))]
    private void AddProfile()
    {
        var name = AppSettings.NormalizeProcessName(NewProfileProcess);
        NewProfileProcess = null;
        if (name.Length == 0 || Profiles.Any(p => p.Process.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
        Profiles.Add(new ProfileItemViewModel(this, new AppProfile { Process = name }));
        PersistProfiles();
    }

    private bool CanAddProfile() => !string.IsNullOrWhiteSpace(NewProfileProcess);

    [RelayCommand]
    private void RemoveProfile(ProfileItemViewModel? item)
    {
        if (item == null) return;
        Profiles.Remove(item);
        PersistProfiles();
    }

    internal void PersistProfiles()
    {
        Settings.Current.Apps.Profiles = Profiles.Select(p => p.Profile).ToList();
        Settings.NotifyChanged();
    }

    internal static LanguageInfo FindLanguage(IReadOnlyList<LanguageInfo> options, string? code) =>
        options.FirstOrDefault(l => string.Equals(l.Code, code ?? "", StringComparison.OrdinalIgnoreCase)) ?? DefaultLanguage;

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

/// <summary>Edição de um perfil por aplicativo (idiomas e motor preferido; "Padrão" herda a configuração global).</summary>
public sealed class ProfileItemViewModel : ObservableObject
{
    private readonly AppsViewModel _owner;

    public ProfileItemViewModel(AppsViewModel owner, AppProfile profile)
    {
        _owner = owner;
        Profile = profile;
    }

    public AppProfile Profile { get; }
    public string Process => Profile.Process;

    public LanguageInfo OutgoingSource
    {
        get => AppsViewModel.FindLanguage(_owner.SourceOptions, Profile.OutgoingSource);
        set { Profile.OutgoingSource = Normalize(value.Code); Changed(nameof(OutgoingSource)); }
    }

    public LanguageInfo OutgoingTarget
    {
        get => AppsViewModel.FindLanguage(_owner.TargetOptions, Profile.OutgoingTarget);
        set { Profile.OutgoingTarget = Normalize(value.Code); Changed(nameof(OutgoingTarget)); }
    }

    public LanguageInfo IncomingTarget
    {
        get => AppsViewModel.FindLanguage(_owner.TargetOptions, Profile.IncomingTarget);
        set { Profile.IncomingTarget = Normalize(value.Code); Changed(nameof(IncomingTarget)); }
    }

    public AppsViewModel.EngineOption PreferredEngine
    {
        get => _owner.EngineOptions.FirstOrDefault(e => e.Id == (Profile.PreferredEngine ?? "")) ?? _owner.EngineOptions[0];
        set { Profile.PreferredEngine = Normalize(value.Id); Changed(nameof(PreferredEngine)); }
    }

    private static string? Normalize(string code) => code.Length == 0 ? null : code;

    private void Changed(string property)
    {
        OnPropertyChanged(property);
        _owner.PersistProfiles();
    }
}
