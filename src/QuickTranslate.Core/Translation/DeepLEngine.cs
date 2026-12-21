using System.Net;
using System.Text;
using System.Text.Json;

namespace QuickTranslate.Core.Translation;

/// <summary>
/// DeepL API Free (oficial). Exige uma chave gratuita (termina em ":fx"), guardada com DPAPI; o plano gratuito
/// permite 500 mil caracteres por mês. Requisição POST com JSON e cabeçalho Authorization (o texto nunca vai na URL).
/// </summary>
public sealed class DeepLEngine : ITranslationEngine
{
    public const string EngineId = "deepl-free";
    private const string Endpoint = "https://api-free.deepl.com/v2/translate";
    private const int MaxChunkLength = 20000;

    private readonly HttpClient _http;
    private readonly Func<string?> _apiKey;
    private readonly Func<TimeSpan> _timeout;

    public DeepLEngine(HttpClient http, Func<string?> apiKey, Func<TimeSpan>? timeout = null)
    {
        _http = http;
        _apiKey = apiKey;
        _timeout = timeout ?? (() => TimeSpan.FromSeconds(12));
    }

    public string Id => EngineId;
    public string DisplayName => "DeepL API Free";
    public bool RequiresExternalService => true;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey());
    public string? ConfigurationHint => "Informe a chave da DeepL API Free (termina em \":fx\") em Motores de tradução.";

    public string PrivacyNote =>
        "O texto selecionado é enviado aos servidores da DeepL (api-free.deepl.com) com a sua chave gratuita. " +
        "No plano gratuito a DeepL pode usar os textos para melhorar seus serviços, conforme os termos dela. " +
        "Limite do plano gratuito: 500 mil caracteres por mês.";

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return new TranslationResult(request.Text, Id);

        var key = _apiKey()?.Trim();
        if (string.IsNullOrEmpty(key))
            throw new TranslationException(Id, "A chave da DeepL não foi configurada.");

        var sb = new StringBuilder();
        string? detected = null;
        foreach (var chunk in TextChunker.Split(request.Text, MaxChunkLength))
        {
            sb.Append(chunk.Leading);
            if (chunk.Content.Length > 0)
            {
                var (text, lang) = await TranslateChunkAsync(chunk.Content, request, key, cancellationToken).ConfigureAwait(false);
                sb.Append(text);
                detected ??= lang;
            }

            sb.Append(chunk.Trailing);
        }

        return new TranslationResult(sb.ToString(), Id, detected);
    }

    private async Task<(string Text, string? Detected)> TranslateChunkAsync(string text, TranslationRequest request, string key, CancellationToken ct)
    {
        var payload = new Dictionary<string, object?>
        {
            ["text"] = new[] { text },
            ["target_lang"] = MapTarget(request.TargetLanguage),
            ["preserve_formatting"] = true,
        };
        if (!string.Equals(request.SourceLanguage, "auto", StringComparison.OrdinalIgnoreCase))
            payload["source_lang"] = HttpEngineSupport.BaseLanguage(request.SourceLanguage).ToUpperInvariant();

        using var message = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };
        message.Headers.TryAddWithoutValidation("Authorization", "DeepL-Auth-Key " + key);

        var (status, body) = await HttpEngineSupport.SendAsync(_http, message, _timeout(), Id, DisplayName, ct).ConfigureAwait(false);
        switch ((int)status)
        {
            case 200:
                return ParseResponse(body);
            case 401 or 403:
                throw new TranslationException(Id, "A DeepL recusou a chave de API (verifique se é uma chave gratuita terminada em \":fx\").");
            case 456:
                throw new TranslationException(Id, "A cota mensal gratuita da DeepL foi atingida.");
            case 429 or 529:
                throw new TranslationException(Id, "A DeepL limitou as requisições. Tente novamente em instantes.", isTransient: true);
            default:
                throw new TranslationException(Id, $"A DeepL respondeu HTTP {(int)status}.", isTransient: (int)status >= 500);
        }
    }

    internal static string MapTarget(string code) => code.ToLowerInvariant() switch
    {
        "pt" or "pt-br" => "PT-BR",
        "pt-pt" => "PT-PT",
        "en" or "en-us" => "EN-US",
        "en-gb" => "EN-GB",
        "zh-cn" or "zh" or "zh-hans" => "ZH-HANS",
        "zh-tw" or "zh-hant" => "ZH-HANT",
        _ => HttpEngineSupport.BaseLanguage(code).ToUpperInvariant(),
    };

    internal (string Text, string? Detected) ParseResponse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var first = doc.RootElement.GetProperty("translations")[0];
            var text = first.GetProperty("text").GetString() ?? throw new FormatException("texto ausente");
            string? detected = null;
            if (first.TryGetProperty("detected_source_language", out var d) && d.ValueKind == JsonValueKind.String)
                detected = d.GetString()?.ToLowerInvariant();
            return (text, detected);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or KeyNotFoundException or InvalidOperationException or ArgumentOutOfRangeException)
        {
            throw new TranslationException(Id, "Resposta inesperada da DeepL.", inner: ex);
        }
    }
}
