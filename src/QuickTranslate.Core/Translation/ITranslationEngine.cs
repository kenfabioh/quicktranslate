namespace QuickTranslate.Core.Translation;

/// <summary>Idioma de origem "auto" = detecção automática (quando o motor suporta).</summary>
public sealed record TranslationRequest(string Text, string SourceLanguage, string TargetLanguage);

public sealed record TranslationResult(string Text, string EngineId, string? DetectedSourceLanguage = null);

/// <summary>
/// Contrato de um motor de tradução. Novos motores são adicionados implementando esta interface
/// e registrando-os no <see cref="TranslationService"/>.
/// </summary>
public interface ITranslationEngine
{
    /// <summary>Identificador estável (usado em configurações e consentimento).</summary>
    string Id { get; }

    string DisplayName { get; }

    /// <summary>True se o texto sai da máquina (exige consentimento explícito do usuário).</summary>
    bool RequiresExternalService { get; }

    /// <summary>Texto curto, em português, explicando o que acontece com os dados enviados.</summary>
    string PrivacyNote { get; }

    /// <summary>False se o motor precisa de configuração (chave de API, endereço) que ainda não foi informada.</summary>
    bool IsConfigured => true;

    /// <summary>Orientação, em português, de como configurar o motor (usada quando <see cref="IsConfigured"/> é falso).</summary>
    string? ConfigurationHint => null;

    Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken);
}

/// <summary>Falha de um motor. A mensagem NUNCA deve conter texto do usuário.</summary>
public class TranslationException : Exception
{
    public TranslationException(string engineId, string message, bool isTransient = false, Exception? inner = null)
        : base(message, inner)
    {
        EngineId = engineId;
        IsTransient = isTransient;
    }

    public string EngineId { get; }

    /// <summary>Falha provavelmente temporária (rede, limite de taxa).</summary>
    public bool IsTransient { get; }
}

/// <summary>Nenhum motor habilitado possui consentimento para receber texto.</summary>
public sealed class ConsentRequiredException : Exception
{
    public ConsentRequiredException(string engineId, string engineDisplayName, string privacyNote)
        : base($"É necessário autorizar o envio de texto ao motor \"{engineDisplayName}\".")
    {
        EngineId = engineId;
        EngineDisplayName = engineDisplayName;
        PrivacyNote = privacyNote;
    }

    public string EngineId { get; }
    public string EngineDisplayName { get; }
    public string PrivacyNote { get; }
}

public sealed class NoEngineAvailableException : Exception
{
    public NoEngineAvailableException(string? detail = null)
        : base(detail ?? "Nenhum motor de tradução está habilitado. Habilite um em \"Motores de tradução\".") { }
}

public sealed class AllEnginesFailedException : Exception
{
    public AllEnginesFailedException(IReadOnlyList<string> failures)
        : base("Todos os motores de tradução falharam: " + string.Join("; ", failures))
    {
        Failures = failures;
    }

    public IReadOnlyList<string> Failures { get; }
}
