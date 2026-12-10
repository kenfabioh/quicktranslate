using QuickTranslate.App.Services;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.App.ViewModels;

public sealed record ThemeOption(ThemeMode Mode, string Label);

public sealed class GeneralViewModel : PageViewModel
{
    private string? _error;

    public GeneralViewModel(SettingsService settings) : base("Geral", "", settings)
    {
    }

    public IReadOnlyList<ThemeOption> ThemeOptions { get; } = new[]
    {
        new ThemeOption(ThemeMode.System, "Automático (seguir o Windows)"),
        new ThemeOption(ThemeMode.Light, "Claro"),
        new ThemeOption(ThemeMode.Dark, "Escuro"),
    };

    public ThemeOption SelectedTheme
    {
        get => ThemeOptions.First(t => t.Mode == Settings.Current.General.Theme);
        set => SetSetting(() => Settings.Current.General.Theme, v => Settings.Current.General.Theme = v, value.Mode);
    }

    public bool StartWithWindows
    {
        get => Settings.Current.General.StartWithWindows;
        set
        {
            if (Settings.Current.General.StartWithWindows == value) return;
            try
            {
                AutostartService.SetEnabled(value);
                Error = null;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
            {
                Error = "Não foi possível alterar a inicialização com o Windows: " + ex.Message;
                OnPropertyChanged();
                return;
            }

            SetSetting(() => Settings.Current.General.StartWithWindows, v => Settings.Current.General.StartWithWindows = v, value);
        }
    }

    public bool StartMinimized
    {
        get => Settings.Current.General.StartMinimized;
        set => SetSetting(() => Settings.Current.General.StartMinimized, v => Settings.Current.General.StartMinimized = v, value);
    }

    public bool CloseToTray
    {
        get => Settings.Current.General.CloseToTray;
        set => SetSetting(() => Settings.Current.General.CloseToTray, v => Settings.Current.General.CloseToTray = v, value);
    }

    public bool ShowStatusOverlay
    {
        get => Settings.Current.General.ShowStatusOverlay;
        set => SetSetting(() => Settings.Current.General.ShowStatusOverlay, v => Settings.Current.General.ShowStatusOverlay = v, value);
    }

    public string? Error
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }
}
