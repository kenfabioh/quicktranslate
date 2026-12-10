using System.Collections.ObjectModel;
using System.IO;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QuickTranslate.App.Services;
using QuickTranslate.Core.Settings;
using QuickTranslate.Core.Translation;

namespace QuickTranslate.App.ViewModels;

public sealed partial class ConsentItemViewModel : ObservableObject
{
    private readonly PrivacyViewModel _owner;

    public ConsentItemViewModel(PrivacyViewModel owner, ITranslationEngine engine, bool granted)
    {
        _owner = owner;
        Engine = engine;
        _granted = granted;
    }

    public ITranslationEngine Engine { get; }
    public string Name => Engine.DisplayName;
    public string Note => Engine.PrivacyNote;

    [ObservableProperty]
    private bool _granted;

    partial void OnGrantedChanged(bool value) => _owner.SetConsent(Engine.Id, value);
}

public sealed partial class PrivacyViewModel : PageViewModel
{
    public PrivacyViewModel(SettingsService settings, TranslationService translator) : base("Privacidade", "", settings)
    {
        foreach (var engine in translator.Engines.Where(e => e.RequiresExternalService))
            Consents.Add(new ConsentItemViewModel(this, engine,
                settings.Current.Privacy.ConsentedEngines.Contains(engine.Id, StringComparer.OrdinalIgnoreCase)));
    }

    public ObservableCollection<ConsentItemViewModel> Consents { get; } = new();

    public IReadOnlyList<string> Principles { get; } = new[]
    {
        "O QuickTranslate não modifica o Discord, não injeta código, não usa tokens de usuário nem APIs privadas.",
        "Ele não monitora o que você digita: o texto só é lido quando você aciona um atalho.",
        "Nenhuma mensagem é armazenada, e o log local nunca contém o conteúdo das mensagens.",
        "Nada é enviado automaticamente: \"traduzir e enviar\" só existe se você ativá-lo, e a mensagem só é enviada pelo atalho.",
        "Texto só é enviado a serviços externos de tradução depois da sua autorização, por motor.",
        "Seu conteúdo anterior da área de transferência é restaurado após cada tradução, sempre que possível.",
    };

    public bool DiagnosticLog
    {
        get => Settings.Current.Advanced.DiagnosticLog;
        set => SetSetting(() => Settings.Current.Advanced.DiagnosticLog, v => Settings.Current.Advanced.DiagnosticLog = v, value);
    }

    public string DataFolder => SettingsStore.DefaultDirectory;

    internal void SetConsent(string engineId, bool granted)
    {
        var list = Settings.Current.Privacy.ConsentedEngines;
        var has = list.Contains(engineId, StringComparer.OrdinalIgnoreCase);
        if (granted && !has) list.Add(engineId);
        else if (!granted && has) list.RemoveAll(i => string.Equals(i, engineId, StringComparison.OrdinalIgnoreCase));
        Settings.NotifyChanged();
    }

    [RelayCommand]
    private void RevokeAll()
    {
        foreach (var c in Consents) c.Granted = false;
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        Directory.CreateDirectory(DataFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{DataFolder}\"") { UseShellExecute = true });
    }
}
