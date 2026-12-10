using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using QuickTranslate.App.Services;

namespace QuickTranslate.App.ViewModels;

/// <summary>Base das seções da tela de configurações.</summary>
public abstract class PageViewModel : ObservableObject
{
    protected PageViewModel(string title, string glyph, SettingsService settings)
    {
        Title = title;
        Glyph = glyph;
        Settings = settings;
    }

    public string Title { get; }

    /// <summary>Código de glifo da fonte Segoe MDL2 Assets.</summary>
    public string Glyph { get; }

    protected SettingsService Settings { get; }

    /// <summary>Atualiza uma configuração, notifica a interface e agenda o salvamento.</summary>
    protected bool SetSetting<T>(Func<T> get, Action<T> set, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(get(), value)) return false;
        set(value);
        OnPropertyChanged(name);
        Settings.NotifyChanged();
        return true;
    }
}
