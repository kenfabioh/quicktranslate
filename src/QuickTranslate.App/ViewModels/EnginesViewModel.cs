using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickTranslate.App.Services;
using QuickTranslate.Core.Security;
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

    /// <summary>Nome do segredo (DPAPI) com a chave de API do motor; null se o motor não usa chave.</summary>
    public string? SecretName => Id switch
    {
        DeepLEngine.EngineId => SecretNames.DeepLApiKey,
        LibreTranslateEngine.EngineId => SecretNames.LibreTranslateApiKey,
        _ => null,
    };

    public bool UsesApiKey => SecretName != null;
    public bool UsesUrl => Id is LibreTranslateEngine.EngineId or OllamaEngine.EngineId;
    public bool UsesModel => Id == OllamaEngine.EngineId;
    public bool HasConfig => UsesApiKey || UsesUrl;
    public string UrlLabel => Id == OllamaEngine.EngineId ? "Endereço do Ollama" : "Endereço da instância";
    public string KeyLabel => Id == LibreTranslateEngine.EngineId ? "Chave de API (opcional)" : "Chave de API (termina em :fx)";
    public string KeyStatus => _owner.HasKey(this) ? "Chave salva (protegida pelo Windows)." : "Nenhuma chave salva.";
    public string ConfigStatus => Engine.IsConfigured ? "Configurado." : Engine.ConfigurationHint ?? "Requer configuração.";

    public string Url
    {
        get => _owner.UrlOf(Id);
        set
        {
            _owner.SetUrl(Id, value);
            RefreshConfig();
        }
    }

    public string Model
    {
        get => _owner.ModelOf();
        set
        {
            _owner.SetModel(value);
            RefreshConfig();
        }
    }

    internal void RefreshConfig()
    {
        OnPropertyChanged(nameof(Url));
        OnPropertyChanged(nameof(Model));
        OnPropertyChanged(nameof(KeyStatus));
        OnPropertyChanged(nameof(ConfigStatus));
        OnPropertyChanged(nameof(PrivacyNote));
        OnPropertyChanged(nameof(Kind));
    }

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
    private readonly ISecretStore _secrets;
    private bool _loading = true;

    public EnginesViewModel(SettingsService settings, TranslationService translator, IConsentPrompt consent, ISecretStore secrets)
        : base("Motores de tradução", "", settings)
    {
        _translator = translator;
        _consent = consent;
        _secrets = secrets;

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
        "Motores externos só recebem texto depois que você autoriza (em Privacidade ou na primeira tradução). " +
        "Motores que precisam de chave ou endereço só são usados depois de configurados; as chaves ficam protegidas pelo Windows (DPAPI), nunca nas configurações.";

    internal string UrlOf(string engineId) => engineId == OllamaEngine.EngineId
        ? Settings.Current.EngineOptions.OllamaUrl
        : Settings.Current.EngineOptions.LibreTranslateUrl;

    internal string ModelOf() => Settings.Current.EngineOptions.OllamaModel;

    internal bool HasKey(EngineItemViewModel item) => item.SecretName != null && !string.IsNullOrEmpty(_secrets.Get(item.SecretName));

    internal void SetUrl(string engineId, string? value)
    {
        var url = value?.Trim() ?? string.Empty;
        if (url == UrlOf(engineId)) return;
        if (engineId == OllamaEngine.EngineId) Settings.Current.EngineOptions.OllamaUrl = url;
        else Settings.Current.EngineOptions.LibreTranslateUrl = url;

        // O destino do texto mudou: a autorização dada ao servidor anterior não vale para o novo.
        Settings.Current.Privacy.ConsentedEngines.RemoveAll(id => id.Equals(engineId, StringComparison.OrdinalIgnoreCase));
        Settings.NotifyChanged();
    }

    internal void SetModel(string? value)
    {
        var model = value?.Trim() ?? string.Empty;
        if (model == Settings.Current.EngineOptions.OllamaModel) return;
        Settings.Current.EngineOptions.OllamaModel = model;
        Settings.NotifyChanged();
    }

    internal void SaveKey(EngineItemViewModel item, string key)
    {
        if (item.SecretName == null) return;
        key = key.Trim();
        if (key.Length == 0) return;
        _secrets.Set(item.SecretName, key);
        item.RefreshConfig();
    }

    internal void RemoveKey(EngineItemViewModel item)
    {
        if (item.SecretName == null) return;
        _secrets.Remove(item.SecretName);
        item.RefreshConfig();
    }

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
