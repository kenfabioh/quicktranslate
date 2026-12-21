using System.Net;

namespace QuickTranslate.Core.Translation;

/// <summary>Envio HTTP com tempo limite por requisição e classificação padronizada de falhas (sem texto do usuário nas mensagens).</summary>
internal static class HttpEngineSupport
{
    public static async Task<(HttpStatusCode Status, string Body)> SendAsync(
        HttpClient http, HttpRequestMessage message, TimeSpan timeout, string engineId, string displayName, CancellationToken ct)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);
        try
        {
            using var response = await http.SendAsync(message, HttpCompletionOption.ResponseContentRead, timeoutCts.Token).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
            return (response.StatusCode, body);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TranslationException(engineId, $"Tempo esgotado ao contatar {displayName}.", isTransient: true);
        }
        catch (HttpRequestException ex)
        {
            throw new TranslationException(engineId, $"Falha de rede ao contatar {displayName}.", isTransient: true, inner: ex);
        }
    }

    /// <summary>Remove a região do código ("pt-BR" → "PT") para motores que usam só o idioma.</summary>
    public static string BaseLanguage(string code) => code.Split('-', '_')[0];
}
