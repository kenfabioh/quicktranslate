using System.Windows;
using QuickTranslate.Core.Settings;
using CoreTheme = QuickTranslate.Core.Settings.ThemeMode;

namespace QuickTranslate.App.Services;

/// <summary>Aplica o tema Fluent nativo do WPF (.NET 9+): automático (segue o Windows), claro ou escuro.</summary>
public static class ThemeService
{
    public static void Apply(CoreTheme mode)
    {
        Application.Current.ThemeMode = mode switch
        {
            CoreTheme.Light => System.Windows.ThemeMode.Light,
            CoreTheme.Dark => System.Windows.ThemeMode.Dark,
            _ => System.Windows.ThemeMode.System,
        };
    }
}
