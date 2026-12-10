using CommunityToolkit.Mvvm.Input;
using QuickTranslate.App.Services;
using QuickTranslate.Core.Hotkeys;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.App.ViewModels;

public sealed partial class HotkeysViewModel : PageViewModel
{
    private readonly GlobalHotkeyManager _hotkeys;
    private string? _error;

    public HotkeysViewModel(SettingsService settings, GlobalHotkeyManager hotkeys) : base("Atalhos", "", settings)
    {
        _hotkeys = hotkeys;
        hotkeys.StatusChanged += () =>
        {
            OnPropertyChanged(nameof(TranslateReplaceStatus));
            OnPropertyChanged(nameof(TranslateAndSendStatus));
        };
    }

    public string TranslateReplace
    {
        get => Settings.Current.Hotkeys.TranslateReplace;
        set => Apply(value, Settings.Current.Hotkeys.TranslateAndSend, Settings.Current.Hotkeys.TranslateAndSendEnabled,
            v => Settings.Current.Hotkeys.TranslateReplace = v);
    }

    public string TranslateAndSend
    {
        get => Settings.Current.Hotkeys.TranslateAndSend;
        set => Apply(value, Settings.Current.Hotkeys.TranslateReplace, true,
            v => Settings.Current.Hotkeys.TranslateAndSend = v);
    }

    public bool TranslateAndSendEnabled
    {
        get => Settings.Current.Hotkeys.TranslateAndSendEnabled;
        set
        {
            if (SetSetting(() => Settings.Current.Hotkeys.TranslateAndSendEnabled, v => Settings.Current.Hotkeys.TranslateAndSendEnabled = v, value))
                OnPropertyChanged(nameof(TranslateAndSendStatus));
        }
    }

    public string TranslateReplaceStatus => StatusOf(HotkeyId.TranslateReplace);

    public string TranslateAndSendStatus => TranslateAndSendEnabled ? StatusOf(HotkeyId.TranslateAndSend) : "Desativado (ative a opção acima para usar).";

    public string? Error
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }

    private string StatusOf(HotkeyId id) => _hotkeys.Status.TryGetValue(id, out var s) ? s.Message : "—";

    private void Apply(string value, string other, bool otherActive, Action<string> assign, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (!HotkeyGesture.TryParse(value, out var gesture))
        {
            Error = "Atalho inválido. Use ao menos um modificador (Ctrl, Alt, Shift ou Win) mais uma tecla.";
            OnPropertyChanged(name);
            return;
        }

        if (otherActive && HotkeyGesture.TryParse(other, out var otherGesture) && otherGesture == gesture)
        {
            Error = "Esse atalho já está sendo usado por outra ação.";
            OnPropertyChanged(name);
            return;
        }

        Error = null;
        assign(gesture.ToString());
        OnPropertyChanged(name);
        Settings.NotifyChanged();
    }

    [RelayCommand]
    private void RestoreDefaults()
    {
        Error = null;
        Settings.Current.Hotkeys.TranslateReplace = HotkeySettings.DefaultTranslateReplace;
        Settings.Current.Hotkeys.TranslateAndSend = HotkeySettings.DefaultTranslateAndSend;
        OnPropertyChanged(nameof(TranslateReplace));
        OnPropertyChanged(nameof(TranslateAndSend));
        Settings.NotifyChanged();
    }
}
