using CommunityToolkit.Mvvm.Input;
using QuickTranslate.App.Services;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.App.ViewModels;

public sealed partial class AdvancedViewModel : PageViewModel
{
    public AdvancedViewModel(SettingsService settings) : base("Configurações avançadas", "", settings)
    {
    }

    private AdvancedSettings A => Settings.Current.Advanced;

    public bool RestoreClipboard
    {
        get => A.RestoreClipboard;
        set => SetSetting(() => A.RestoreClipboard, v => A.RestoreClipboard = v, value);
    }

    public bool PreferSelection
    {
        get => A.PreferSelection;
        set => SetSetting(() => A.PreferSelection, v => A.PreferSelection = v, value);
    }

    public int PasteDelayMs
    {
        get => A.PasteDelayMs;
        set => SetNumber(() => A.PasteDelayMs, v => A.PasteDelayMs = v, value);
    }

    public int CopyTimeoutMs
    {
        get => A.CopyTimeoutMs;
        set => SetNumber(() => A.CopyTimeoutMs, v => A.CopyTimeoutMs = v, value);
    }

    public int RequestTimeoutSeconds
    {
        get => A.RequestTimeoutSeconds;
        set => SetNumber(() => A.RequestTimeoutSeconds, v => A.RequestTimeoutSeconds = v, value);
    }

    public int MaxTextLength
    {
        get => A.MaxTextLength;
        set => SetNumber(() => A.MaxTextLength, v => A.MaxTextLength = v, value);
    }

    private void SetNumber(Func<int> get, Action<int> set, int value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetSetting(get, set, value, name))
        {
            Settings.Current.Normalize();      // aplica os limites mínimos/máximos
            OnPropertyChanged(name);           // reflete o valor ajustado na caixa de texto
        }
    }

    [RelayCommand]
    private void RestoreDefaults()
    {
        Settings.Current.Advanced = new AdvancedSettings();
        foreach (var n in new[] { nameof(RestoreClipboard), nameof(PreferSelection), nameof(PasteDelayMs), nameof(CopyTimeoutMs), nameof(RequestTimeoutSeconds), nameof(MaxTextLength) })
            OnPropertyChanged(n);
        Settings.NotifyChanged();
    }
}
