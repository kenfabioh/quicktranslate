using System.Text;
using System.Text.Json;

namespace QuickTranslate.Core.Translation;

/// <summary>
/// LibreTranslate (código aberto, AGPLv3) em uma instância informada pelo usuário — normalmente própria
/// (ex.: http://localhost:5000, e então o texto não sai do computador). A instância pública oficial exige chave paga.
/// Requisição POST com JSON; chave opcional guardada com DPAPI.
/// </summary>
public sealed class LibreTranslateEngine : ITranslationEngine
{
    public const string EngineId = "libretranslate";
    private const int MaxChunkLength = 2000;

    private readonly HttpClient _http;
    private readonly Func<string?> _baseUrl;
    private readonly Func<string?> _apiKey;
    private readonly Func<TimeSpan> _timeout;

    public LibreTranslateEngine(HttpClient http, Func<string?> baseUrl, Func<string?> apiKey, Func<TimeSpan>? timeout = null)
    {
        _http = http;
        _baseUrl = baseUrl;
        _apiKey = apiKey;
        _timeout = timeout ?? (() => TimeSpan.FromSeconds(12));
    }

    public string Id => EngineId;
    public string DisplayName => "LibreTranslate (instância própria)";

    private Uri? BaseUri =>
        Uri.TryCreate(_baseUrl()?.Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? u : null;

    public bool IsConfigured => BaseUri != null;
    public string? ConfigurationHint => "Informe o endereço da sua instância LibreTranslate (ex.: http://localhost:5000) em Motores de tradução.";

    /// <summary>Instância no próprio computador (localhost) não envia o texto para fora.</summary>
    public bool RequiresExternalService => BaseUri is not { IsLoopback: true };

    public string PrivacyNote => BaseUri is { IsLoopback: true }
        ? "A tradução é feita pela instância LibreTranslate neste computador; o texto não sai da máquina."
        : "O texto selecionado é enviado à instância LibreTranslate configurada por você" +
          (BaseUri != null ? $" ({BaseUri.Host})" : "") + ". A privacidade depende de quem administra esse servidor.";

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return new TranslationResult(request.Text, Id);

        var baseUri = BaseUri ?? throw new TranslationException(Id, "O endereço da instância LibreTranslate não foi configurado.");

        var sb = new StringBuilder();
        string? detected = null;
        foreach (var chunk in TextChunker.Split(request.Text, MaxChunkLength))
        {
            sb.Append(chunk.Leading);
            if (chunk.Content.Length > 0)
            {
                var (text, lang) = await TranslateChunkAsync(baseUri, chunk.Content, request, cancellationToken).ConfigureAwait(false);
                sb.Append(text);
                detected ??= lang;
            }

            sb.Append(chunk.Trailing);
        }

        return new TranslationResult(sb.ToString(), Id, detected);
    }

    private async Task<(string Text, string? Detected)> TranslateChunkAsync(Uri baseUri, string text, TranslationRequest request, CancellationToken ct)
    {
        var payload = new Dictionary<string, string>
        {
            ["q"] = text,
            ["source"] = request.SourceLanguage.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "auto" : Map(request.SourceLanguage),
            ["target"] = Map(request.TargetLanguage),
            ["format"] = "text",
        };
        var key = _apiKey()?.Trim();
        if (!string.IsNullOrEmpty(key)) payload["api_key"] = key;

        var endpoint = new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/translate");
        using var message = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"),
        };

        var (status, body) = await HttpEngineSupport.SendAsync(_http, message, _timeout(), Id, "a instância LibreTranslate", ct).ConfigureAwait(false);
        switch ((int)status)
        {
            case 200:
                return ParseResponse(body);
            case 400:
                throw new TranslationException(Id, "A instância LibreTranslate recusou a requisição (idioma não suportado ou texto longo demais).");
            case 401 or 403:
                throw new TranslationException(Id, "A instância LibreTranslate exige uma chave de API válida.");
            case 429:
                throw new TranslationException(Id, "A instância LibreTranslate limitou as requisições. Tente novamente em instantes.", isTransient: true);
            default:
                throw new TranslationException(Id, $"A instância LibreTranslate respondeu HTTP {(int)status}.", isTransient: (int)status >= 500);
        }
    }

    private static string Map(string code) => code.ToLowerInvariant() switch
    {
        "zh-cn" or "zh-hans" => "zh",
        "zh-tw" or "zh-hant" => "zt",
        _ => HttpEngineSupport.BaseLanguage(code).ToLowerInvariant(),
    };

    internal (string Text, string? Detected) ParseResponse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var text = root.GetProperty("translatedText").GetString() ?? throw new FormatException("texto ausente");
            string? detected = null;
            if (root.TryGetProperty("detectedLanguage", out var d) && d.ValueKind == JsonValueKind.Object &&
                d.TryGetProperty("language", out var l) && l.ValueKind == JsonValueKind.String)
                detected = l.GetString();
            return (text, detected);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            throw new TranslationException(Id, "Resposta inesperada da instância LibreTranslate.", inner: ex);
        }
    }
}
