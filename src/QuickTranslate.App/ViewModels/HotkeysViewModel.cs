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
            OnPropertyChanged(nameof(TranslateIncomingStatus));
        };
    }

    public string TranslateReplace
    {
        get => Settings.Current.Hotkeys.TranslateReplace;
        set => Apply(value, v => Settings.Current.Hotkeys.TranslateReplace = v, Others(HotkeyId.TranslateReplace));
    }

    public string TranslateAndSend
    {
        get => Settings.Current.Hotkeys.TranslateAndSend;
        set => Apply(value, v => Settings.Current.Hotkeys.TranslateAndSend = v, Others(HotkeyId.TranslateAndSend));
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

    public string TranslateIncoming
    {
        get => Settings.Current.Hotkeys.TranslateIncoming;
        set => Apply(value, v => Settings.Current.Hotkeys.TranslateIncoming = v, Others(HotkeyId.TranslateIncoming));
    }

    public bool TranslateIncomingEnabled
    {
        get => Settings.Current.Hotkeys.TranslateIncomingEnabled;
        set
        {
            if (SetSetting(() => Settings.Current.Hotkeys.TranslateIncomingEnabled, v => Settings.Current.Hotkeys.TranslateIncomingEnabled = v, value))
                OnPropertyChanged(nameof(TranslateIncomingStatus));
        }
    }

    public string TranslateIncomingStatus => TranslateIncomingEnabled ? StatusOf(HotkeyId.TranslateIncoming) : "Desativado (ative a opção acima para usar).";

    public string TranslateReplaceStatus => StatusOf(HotkeyId.TranslateReplace);

    public string TranslateAndSendStatus => TranslateAndSendEnabled ? StatusOf(HotkeyId.TranslateAndSend) : "Desativado (ative a opção acima para usar).";

    public string? Error
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }

    private string StatusOf(HotkeyId id) => _hotkeys.Status.TryGetValue(id, out var s) ? s.Message : "—";

    /// <summary>Atalhos das outras ações que estão ativos (para detectar duplicatas).</summary>
    private IEnumerable<string> Others(HotkeyId self)
    {
        var h = Settings.Current.Hotkeys;
        if (self != HotkeyId.TranslateReplace) yield return h.TranslateReplace;
        if (self != HotkeyId.TranslateAndSend && h.TranslateAndSendEnabled) yield return h.TranslateAndSend;
        if (self != HotkeyId.TranslateIncoming && h.TranslateIncomingEnabled) yield return h.TranslateIncoming;
    }

    private void Apply(string value, Action<string> assign, IEnumerable<string> others, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (!HotkeyGesture.TryParse(value, out var gesture))
        {
            Error = "Atalho inválido. Use ao menos um modificador (Ctrl, Alt, Shift ou Win) mais uma tecla.";
            OnPropertyChanged(name);
            return;
        }

        if (others.Any(o => HotkeyGesture.TryParse(o, out var og) && og == gesture))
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
        Settings.Current.Hotkeys.TranslateIncoming = HotkeySettings.DefaultTranslateIncoming;
        OnPropertyChanged(nameof(TranslateIncoming));
        OnPropertyChanged(nameof(TranslateReplace));
        OnPropertyChanged(nameof(TranslateAndSend));
        Settings.NotifyChanged();
    }
}
