using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickTranslate.App.Services;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.App.ViewModels;

public sealed partial class GlossaryViewModel : PageViewModel
{
    public GlossaryViewModel(SettingsService settings) : base("Glossário", "", settings)
    {
        foreach (var t in settings.Current.Glossary.ProtectedTerms) Terms.Add(t);
        foreach (var e in settings.Current.Glossary.Entries) Entries.Add(e);
    }

    public ObservableCollection<GlossaryEntry> Entries { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddEntryCommand))]
    private string _newEntryTerm = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddEntryCommand))]
    private string _newEntryTranslation = string.Empty;

    [RelayCommand(CanExecute = nameof(CanAddEntry))]
    private void AddEntry()
    {
        var term = NewEntryTerm.Trim();
        var translation = NewEntryTranslation.Trim();
        NewEntryTerm = string.Empty;
        NewEntryTranslation = string.Empty;
        if (term.Length == 0 || translation.Length == 0) return;

        var existing = Entries.FirstOrDefault(e => e.Term.Equals(term, StringComparison.OrdinalIgnoreCase));
        if (existing != null) Entries.Remove(existing);   // atualizar a tradução de um termo já existente
        Entries.Add(new GlossaryEntry(term, translation));
        PersistEntries();
    }

    private bool CanAddEntry() => !string.IsNullOrWhiteSpace(NewEntryTerm) && !string.IsNullOrWhiteSpace(NewEntryTranslation);

    [RelayCommand]
    private void RemoveEntry(GlossaryEntry? entry)
    {
        if (entry == null) return;
        Entries.Remove(entry);
        PersistEntries();
    }

    private void PersistEntries()
    {
        Settings.Current.Glossary.Entries = Entries.ToList();
        Settings.NotifyChanged();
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
