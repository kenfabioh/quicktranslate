using System.Net;
using System.Text;
using System.Text.Json;

namespace QuickTranslate.Core.Translation;

/// <summary>
/// Motor baseado no endpoint público NÃO OFICIAL do Google Tradutor (translate_a/single, client=gtx).
/// Gratuito e sem chave, mas sem garantia de disponibilidade, limites ou continuidade, e sem
/// termos de uso formais para este endpoint. Veja docs/DECISIONS.md (ADR-004).
/// </summary>
public sealed class GoogleTranslateEngine : ITranslationEngine
{
    public const string EngineId = "google-unofficial";
    private const int MaxChunkLength = 3500;
    private const string Endpoint = "https://translate.googleapis.com/translate_a/single";

    private const int MaxRetries = 2;

    private readonly HttpClient _http;
    private readonly Func<TimeSpan> _timeout;
    private readonly Func<int, TimeSpan> _retryDelay;

    /// <param name="http">Cliente HTTP (idealmente com Timeout infinito; o tempo limite é aplicado por requisição).</param>
    /// <param name="timeout">Fornece o tempo limite por requisição (padrão: 12 s).</param>
    /// <param name="retryDelay">Espera antes da n-ésima nova tentativa após limitação (HTTP 429/503); padrão 0,7 s, 2 s.</param>
    public GoogleTranslateEngine(HttpClient http, Func<TimeSpan>? timeout = null, Func<int, TimeSpan>? retryDelay = null)
    {
        _http = http;
        _timeout = timeout ?? (() => TimeSpan.FromSeconds(12));
        _retryDelay = retryDelay ?? (attempt => TimeSpan.FromMilliseconds(attempt == 0 ? 700 : 2000));
    }

    /// <summary>O serviço pediu para reduzir o ritmo (429/503). Pode ser repetido com espera.</summary>
    private sealed class ThrottledException : TranslationException
    {
        public ThrottledException(string engineId, string message, TimeSpan? retryAfter)
            : base(engineId, message, isTransient: true) => RetryAfter = retryAfter;

        public TimeSpan? RetryAfter { get; }
    }

    public string Id => EngineId;
    public string DisplayName => "Google Tradutor (não oficial)";
    public bool RequiresExternalService => true;

    public string PrivacyNote =>
        "O texto selecionado é enviado aos servidores do Google (translate.googleapis.com) por um endpoint " +
        "público não oficial, sem chave de API. O Google pode registrar o conteúdo conforme sua política de privacidade. " +
        "Não há garantia de disponibilidade.";

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return new TranslationResult(request.Text, Id);

        var sb = new StringBuilder();
        string? detected = null;
        foreach (var chunk in TextChunker.Split(request.Text, MaxChunkLength))
        {
            sb.Append(chunk.Leading);
            if (chunk.Content.Length > 0)
            {
                var (translated, lang) = await TranslateChunkAsync(chunk.Content, request, cancellationToken).ConfigureAwait(false);
                sb.Append(translated);
                detected ??= lang;
            }

            sb.Append(chunk.Trailing);
        }

        return new TranslationResult(sb.ToString(), Id, detected);
    }

    /// <summary>Tenta novamente, de forma educada (espera crescente e respeitando Retry-After), quando o serviço limita o ritmo.</summary>
    private async Task<(string Text, string? Detected)> TranslateChunkAsync(
        string text, TranslationRequest request, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await TranslateChunkOnceAsync(text, request, ct).ConfigureAwait(false);
            }
            catch (ThrottledException ex) when (attempt < MaxRetries)
            {
                var wait = ex.RetryAfter is { } ra && ra < TimeSpan.FromSeconds(5) ? ra : _retryDelay(attempt);
                await Task.Delay(wait, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task<(string Text, string? Detected)> TranslateChunkOnceAsync(
        string text, TranslationRequest request, CancellationToken ct)
    {
        var url = $"{Endpoint}?client=gtx&dt=t&dj=0&ie=UTF-8&oe=UTF-8" +
                  $"&sl={Uri.EscapeDataString(request.SourceLanguage)}&tl={Uri.EscapeDataString(request.TargetLanguage)}";
        using var content = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("q", text) });
        using var message = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(_timeout());

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(message, HttpCompletionOption.ResponseContentRead, timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TranslationException(Id, "Tempo esgotado ao contatar o Google Tradutor.", isTransient: true);
        }
        catch (HttpRequestException ex)
        {
            throw new TranslationException(Id, "Falha de rede ao contatar o Google Tradutor.", isTransient: true, inner: ex);
        }

        using (response)
        {
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
                throw new ThrottledException(Id,
                    $"O Google Tradutor limitou as requisições (HTTP {(int)response.StatusCode}). Tente novamente em instantes.",
                    response.Headers.RetryAfter?.Delta);
            if (!response.IsSuccessStatusCode)
                throw new TranslationException(Id, $"O Google Tradutor respondeu HTTP {(int)response.StatusCode}.",
                    isTransient: (int)response.StatusCode >= 500);

            string json;
            try
            {
                json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new TranslationException(Id, "Tempo esgotado ao ler a resposta do Google Tradutor.", isTransient: true);
            }

            return ParseResponse(json);
        }
    }

    internal (string Text, string? Detected) ParseResponse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0 ||
                root[0].ValueKind != JsonValueKind.Array)
                throw new FormatException("estrutura inesperada");

            var sb = new StringBuilder();
            foreach (var segment in root[0].EnumerateArray())
            {
                if (segment.ValueKind == JsonValueKind.Array && segment.GetArrayLength() > 0 &&
                    segment[0].ValueKind == JsonValueKind.String)
                    sb.Append(segment[0].GetString());
            }

            string? detected = null;
            if (root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String)
                detected = root[2].GetString();

            return (sb.ToString(), detected);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            throw new TranslationException(Id, "Resposta inesperada do Google Tradutor (o formato do endpoint pode ter mudado).", inner: ex);
        }
    }
}
