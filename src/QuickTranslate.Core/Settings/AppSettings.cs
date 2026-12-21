using System.Text.Json.Serialization;
using QuickTranslate.Core.Hotkeys;

namespace QuickTranslate.Core.Settings;

public enum ThemeMode
{
    System,
    Light,
    Dark,
}

/// <summary>Configurações persistidas em JSON (%APPDATA%\QuickTranslate\settings.json). Nunca contém segredos.</summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 2;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public GeneralSettings General { get; set; } = new();
    public LanguageSettings Languages { get; set; } = new();
    public EngineOptions EngineOptions { get; set; } = new();
    public List<EngineEntry> Engines { get; set; } = new() { new EngineEntry(Translation.GoogleTranslateEngine.EngineId, true) };
    public HotkeySettings Hotkeys { get; set; } = new();
    public AppsSettings Apps { get; set; } = new();
    public GlossarySettings Glossary { get; set; } = new();
    public PrivacySettings Privacy { get; set; } = new();
    public AdvancedSettings Advanced { get; set; } = new();
    public UpdateSettings Updates { get; set; } = new();

    /// <summary>Corrige valores nulos/inválidos (arquivo editado à mão ou de versão antiga).</summary>
    public void Normalize()
    {
        General ??= new();
        Languages ??= new();
        Hotkeys ??= new();
        Apps ??= new();
        Glossary ??= new();
        Privacy ??= new();
        Advanced ??= new();
        Updates ??= new();
        Updates.FeedUrl = Updates.FeedUrl?.Trim() ?? string.Empty;
        // Migração 1 → 2: o endereço de atualizações passou a ter um padrão; quem nunca o preencheu o recebe.
        if (SchemaVersion < 2 && Updates.FeedUrl.Length == 0) Updates.FeedUrl = UpdateSettings.DefaultFeedUrl;
        SchemaVersion = CurrentSchemaVersion;
        Engines ??= new();
        EngineOptions ??= new();
        EngineOptions.LibreTranslateUrl = EngineOptions.LibreTranslateUrl?.Trim() ?? string.Empty;
        EngineOptions.OllamaUrl = string.IsNullOrWhiteSpace(EngineOptions.OllamaUrl) ? "http://localhost:11434" : EngineOptions.OllamaUrl.Trim();
        EngineOptions.OllamaModel = EngineOptions.OllamaModel?.Trim() ?? string.Empty;
        Apps.AllowedProcesses ??= new();
        Apps.Profiles ??= new();
        Glossary.Entries ??= new();
        Glossary.ProtectedTerms ??= new();
        Privacy.ConsentedEngines ??= new();

        if (string.IsNullOrWhiteSpace(Languages.OutgoingSource)) Languages.OutgoingSource = "pt";
        if (string.IsNullOrWhiteSpace(Languages.OutgoingTarget)) Languages.OutgoingTarget = "en";
        if (string.IsNullOrWhiteSpace(Languages.IncomingTarget)) Languages.IncomingTarget = "pt";

        if (!HotkeyGesture.TryParse(Hotkeys.TranslateReplace, out _)) Hotkeys.TranslateReplace = HotkeySettings.DefaultTranslateReplace;
        if (!HotkeyGesture.TryParse(Hotkeys.TranslateAndSend, out _)) Hotkeys.TranslateAndSend = HotkeySettings.DefaultTranslateAndSend;
        if (!HotkeyGesture.TryParse(Hotkeys.TranslateIncoming, out _)) Hotkeys.TranslateIncoming = HotkeySettings.DefaultTranslateIncoming;

        Advanced.PasteDelayMs = Math.Clamp(Advanced.PasteDelayMs, 50, 2000);
        Advanced.CopyTimeoutMs = Math.Clamp(Advanced.CopyTimeoutMs, 100, 3000);
        Advanced.RequestTimeoutSeconds = Math.Clamp(Advanced.RequestTimeoutSeconds, 3, 60);
        Advanced.MaxTextLength = Math.Clamp(Advanced.MaxTextLength, 100, 20000);

        Apps.AllowedProcesses = Apps.AllowedProcesses
            .Select(NormalizeProcessName).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Glossary.Entries = Glossary.Entries
            .Where(e => e != null && !string.IsNullOrWhiteSpace(e.Term) && e.Translation != null)
            .Select(e => new GlossaryEntry(e.Term.Trim(), e.Translation.Trim()))
            .GroupBy(e => e.Term, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        Apps.Profiles = Apps.Profiles
            .Where(p => p != null && !string.IsNullOrWhiteSpace(p.Process))
            .Select(p => { p.Process = NormalizeProcessName(p.Process); return p; })
            .GroupBy(p => p.Process, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        Glossary.ProtectedTerms = Glossary.ProtectedTerms
            .Select(t => t?.Trim() ?? string.Empty).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // Garante que o motor padrão exista na lista (arquivo antigo/vazio).
        if (Engines.Count == 0) Engines.Add(new EngineEntry(Translation.GoogleTranslateEngine.EngineId, true));
    }

    /// <summary>Perfil do aplicativo, se houver.</summary>
    public AppProfile? ProfileFor(string? processName)
    {
        var name = NormalizeProcessName(processName);
        return name.Length == 0 ? null : Apps.Profiles.FirstOrDefault(p => string.Equals(p.Process, name, StringComparison.OrdinalIgnoreCase));
    }

    public static string NormalizeProcessName(string? name)
    {
        var n = (name ?? string.Empty).Trim();
        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n[..^4];
        return n;
    }
}

public sealed class GeneralSettings
{
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ThemeMode Theme { get; set; } = ThemeMode.System;
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    /// <summary>Fechar a janela envia o app para a bandeja em vez de encerrá-lo.</summary>
    public bool CloseToTray { get; set; } = true;
    public bool ShowStatusOverlay { get; set; } = true;
}

public sealed class LanguageSettings
{
    /// <summary>Idioma em que o usuário escreve ("auto" detecta).</summary>
    public string OutgoingSource { get; set; } = "pt";
    public string OutgoingTarget { get; set; } = "en";
    /// <summary>Idioma-alvo da tradução de mensagens recebidas (v0.2.0).</summary>
    public string IncomingTarget { get; set; } = "pt";
}

public sealed record EngineEntry(string Id, bool Enabled);

/// <summary>Opções não secretas dos motores. Chaves de API ficam no armazenamento DPAPI, nunca aqui.</summary>
public sealed class EngineOptions
{
    /// <summary>Endereço da instância LibreTranslate (ex.: http://localhost:5000). Vazio = motor não configurado.</summary>
    public string LibreTranslateUrl { get; set; } = string.Empty;

    /// <summary>Endereço do Ollama (padrão: instância local).</summary>
    public string OllamaUrl { get; set; } = "http://localhost:11434";

    /// <summary>Modelo do Ollama (ex.: gemma3:4b). Vazio = motor não configurado.</summary>
    public string OllamaModel { get; set; } = string.Empty;
}

public sealed class HotkeySettings
{
    public const string DefaultTranslateReplace = "Ctrl+Alt+T";
    public const string DefaultTranslateAndSend = "Ctrl+Alt+Enter";
    public const string DefaultTranslateIncoming = "Ctrl+Alt+R";

    public string TranslateReplace { get; set; } = DefaultTranslateReplace;
    /// <summary>Traduz e pressiona Enter. Desligado por padrão: o usuário precisa ativar explicitamente.</summary>
    public bool TranslateAndSendEnabled { get; set; }
    public string TranslateAndSend { get; set; } = DefaultTranslateAndSend;

    /// <summary>Traduz a mensagem recebida (seleção ou área de transferência) e mostra em uma janela flutuante.</summary>
    public bool TranslateIncomingEnabled { get; set; } = true;
    public string TranslateIncoming { get; set; } = DefaultTranslateIncoming;
}

/// <summary>Ajustes específicos de um aplicativo (campos nulos/vazios herdam a configuração global).</summary>
public sealed class AppProfile
{
    /// <summary>Nome do processo (sem ".exe").</summary>
    public string Process { get; set; } = string.Empty;
    public string? OutgoingSource { get; set; }
    public string? OutgoingTarget { get; set; }
    public string? IncomingTarget { get; set; }

    /// <summary>Motor tentado primeiro neste aplicativo; os demais motores habilitados continuam como fallback.</summary>
    public string? PreferredEngine { get; set; }
}

public sealed class AppsSettings
{
    /// <summary>Perfis por aplicativo (idiomas e motor preferido).</summary>
    public List<AppProfile> Profiles { get; set; } = new();

    /// <summary>Se verdadeiro, os atalhos só funcionam quando um dos aplicativos abaixo está em primeiro plano.</summary>
    public bool RestrictToApps { get; set; } = true;

    /// <summary>Nomes de processo (sem ".exe").</summary>
    public List<string> AllowedProcesses { get; set; } = new() { "Discord", "DiscordPTB", "DiscordCanary" };
}

/// <summary>Tradução personalizada: sempre que <see cref="Term"/> aparecer, usa <see cref="Translation"/>.</summary>
public sealed record GlossaryEntry(string Term, string Translation);

public sealed class GlossarySettings
{
    /// <summary>Termos com tradução fixa (ex.: "servidor" → "server").</summary>
    public List<GlossaryEntry> Entries { get; set; } = new();

    /// <summary>Termos que nunca devem ser traduzidos (nomes de produtos, jargão técnico).</summary>
    public List<string> ProtectedTerms { get; set; } = new();
}

public sealed class PrivacySettings
{
    /// <summary>Ids dos motores externos para os quais o usuário autorizou o envio de texto.</summary>
    public List<string> ConsentedEngines { get; set; } = new();
}

public sealed class AdvancedSettings
{
    public bool RestoreClipboard { get; set; } = true;
    /// <summary>Se verdadeiro, traduz somente a seleção atual (quando houver); caso contrário, o campo inteiro.</summary>
    public bool PreferSelection { get; set; }
    public int PasteDelayMs { get; set; } = 250;
    public int CopyTimeoutMs { get; set; } = 700;
    public int RequestTimeoutSeconds { get; set; } = 12;
    public int MaxTextLength { get; set; } = 4000;
    /// <summary>Log local apenas com metadados (nunca o conteúdo das mensagens).</summary>
    public bool DiagnosticLog { get; set; } = true;
}

public sealed class UpdateSettings
{
    /// <summary>Manifesto publicado pelas releases do repositório oficial (workflow de release; ADR-021).</summary>
    public const string DefaultFeedUrl = "https://github.com/kenfabioh/quicktranslate/releases/latest/download/update.json";

    /// <summary>Endereço (HTTPS) do manifesto de atualização. Vazio = verificação desativada. Nenhuma consulta ocorre sem clique do usuário.</summary>
    public string FeedUrl { get; set; } = DefaultFeedUrl;
}
