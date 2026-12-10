using CommunityToolkit.Mvvm.ComponentModel;

namespace QuickTranslate.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    public MainViewModel(IReadOnlyList<PageViewModel> pages)
    {
        Pages = pages;
        _selectedPage = pages[0];
    }

    public IReadOnlyList<PageViewModel> Pages { get; }

    [ObservableProperty]
    private PageViewModel _selectedPage;

    /// <summary>Aviso global (ex.: atalho em uso por outro aplicativo).</summary>
    [ObservableProperty]
    private string? _warning;
}
