using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickTranslate.App.Services;

namespace QuickTranslate.App.ViewModels;

public sealed partial class GlossaryViewModel : PageViewModel
{
    public GlossaryViewModel(SettingsService settings) : base("Glossário", "", settings)
    {
        foreach (var t in settings.Current.Glossary.ProtectedTerms) Terms.Add(t);
    }

    public ObservableCollection<string> Terms { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    private string _newTerm = string.Empty;

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        var term = NewTerm.Trim();
        NewTerm = string.Empty;
        if (term.Length == 0 || Terms.Contains(term, StringComparer.OrdinalIgnoreCase)) return;
        Terms.Add(term);
        Persist();
    }

    private bool CanAdd() => !string.IsNullOrWhiteSpace(NewTerm);

    [RelayCommand]
    private void Remove(string? term)
    {
        if (term == null) return;
        Terms.Remove(term);
        Persist();
    }

    private void Persist()
    {
        Settings.Current.Glossary.ProtectedTerms = Terms.ToList();
        Settings.NotifyChanged();
    }
}
