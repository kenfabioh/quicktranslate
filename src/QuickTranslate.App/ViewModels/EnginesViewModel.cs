using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickTranslate.App.Services;
using QuickTranslate.Core.Settings;
using QuickTranslate.Core.Translation;
using QuickTranslate.Core.Workflow;

namespace QuickTranslate.App.ViewModels;

public sealed partial class EngineItemViewModel : ObservableObject
{
    private readonly EnginesViewModel _owner;

    public EngineItemViewModel(EnginesViewModel owner, ITranslationEngine engine, bool enabled)
    {
        _owner = owner;
        Engine = engine;
        _enabled = enabled;
    }

    public ITranslationEngine Engine { get; }
    public string Id => Engine.Id;
    public string Name => Engine.DisplayName;
    public string PrivacyNote => Engine.PrivacyNote;
    public string Kind => Engine.RequiresExternalService ? "Serviço externo (o texto sai do computador)" : "Local (o texto não sai do computador)";

    [ObservableProperty]
    private bool _enabled;

    [ObservableProperty]
    private string? _testResult;

    [ObservableProperty]
    private bool _isTesting;

    partial void OnEnabledChanged(bool value) => _owner.Persist();

    [RelayCommand]
    private Task TestAsync() => _owner.TestAsync(this);

    [RelayCommand]
    private void MoveUp() => _owner.Move(this, -1);

    [RelayCommand]
    private void MoveDown() => _owner.Move(this, +1);
}

public sealed class EnginesViewModel : PageViewModel
{
    private readonly TranslationService _translator;
    private readonly IConsentPrompt _consent;
    private bool _loading = true;

    public EnginesViewModel(SettingsService settings, TranslationService translator, IConsentPrompt consent)
        : base("Motores de tradução", "", settings)
    {
        _translator = translator;
        _consent = consent;

        // Respeita a ordem salva; motores novos (ainda não listados) entram no final, desabilitados.
        foreach (var entry in settings.Current.Engines)
        {
            var engine = translator.Find(entry.Id);
            if (engine != null) Items.Add(new EngineItemViewModel(this, engine, entry.Enabled));
        }

        foreach (var engine in translator.Engines.Where(e => Items.All(i => i.Id != e.Id)))
            Items.Add(new EngineItemViewModel(this, engine, false));

        _loading = false;
    }

    public ObservableCollection<EngineItemViewModel> Items { get; } = new();

    public string Explanation =>
        "Os motores habilitados são tentados de cima para baixo: se um falhar, o próximo é usado automaticamente. " +
        "Motores externos só recebem texto depois que você autoriza (em Privacidade ou na primeira tradução).";

    internal void Persist()
    {
        if (_loading) return;
        Settings.Current.Engines = Items.Select(i => new EngineEntry(i.Id, i.Enabled)).ToList();
        Settings.NotifyChanged();
    }

    internal void Move(EngineItemViewModel item, int delta)
    {
        var index = Items.IndexOf(item);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= Items.Count) return;
        Items.Move(index, target);
        Persist();
    }

    internal async Task TestAsync(EngineItemViewModel item)
    {
        item.IsTesting = true;
        item.TestResult = "Testando…";
        try
        {
            var settings = Settings.Current;
            var options = new TranslateOptions(
                "pt", "en", new[] { item.Id },
                id => settings.Privacy.ConsentedEngines.Contains(id, StringComparer.OrdinalIgnoreCase),
                Array.Empty<string>());
            try
            {
                var outcome = await _translator.TranslateAsync("Olá, mundo!", options, CancellationToken.None);
                item.TestResult = $"Funcionando: \"Olá, mundo!\" → \"{outcome.Text}\"";
            }
            catch (ConsentRequiredException consent)
            {
                if (!await _consent.AskAsync(consent.EngineDisplayName, consent.PrivacyNote))
                {
                    item.TestResult = "Teste cancelado: envio de texto não autorizado.";
                    return;
                }

                settings.Privacy.ConsentedEngines.Add(consent.EngineId);
                Settings.NotifyChanged();
                var outcome = await _translator.TranslateAsync("Olá, mundo!", options, CancellationToken.None);
                item.TestResult = $"Funcionando: \"Olá, mundo!\" → \"{outcome.Text}\"";
            }
        }
        catch (Exception ex) when (ex is AllEnginesFailedException or NoEngineAvailableException or TranslationException)
        {
            item.TestResult = "Falhou: " + ex.Message;
        }
        finally
        {
            item.IsTesting = false;
        }
    }
}
