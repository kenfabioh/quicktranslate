using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace QuickTranslate.Core.Updates;

/// <summary>Manifesto de atualização publicado pelo mantenedor (JSON em uma URL HTTPS).</summary>
/// <param name="Version">Versão semântica (ex.: "0.4.1").</param>
/// <param name="Url">Download do instalador (HTTPS).</param>
/// <param name="Sha256">Hash SHA-256 do instalador, em hexadecimal.</param>
public sealed record UpdateManifest(string Version, string Url, string Sha256, long? Size = null, string? Notes = null);

public enum UpdateStatus
{
    /// <summary>Nenhum endereço de atualizações configurado.</summary>
    NotConfigured,
    UpToDate,
    Available,
    Failed,
}

public sealed record UpdateCheckResult(UpdateStatus Status, string Message, UpdateManifest? Manifest = null);

/// <summary>
/// Verifica atualizações e baixa o instalador com conferência de integridade (SHA-256). Só age por ação explícita
/// do usuário; não envia dados dele (somente um GET ao manifesto). Não instala nada: o instalador baixado é aberto
/// pelo usuário. O hash protege contra download corrompido/adulterado em trânsito, mas NÃO prova a autoria: confie
/// somente em um endereço de manifesto que você controla ou conhece.
/// </summary>
public sealed class UpdateChecker
{
    public const long MaxInstallerBytes = 400L * 1024 * 1024;
    private const int MaxManifestBytes = 64 * 1024;

    private static readonly Regex Sha256Hex = new("^[0-9a-fA-F]{64}$", RegexOptions.Compiled);

    private readonly HttpClient _http;
    private readonly Func<string?> _feedUrl;
    private readonly Func<TimeSpan> _timeout;

    public UpdateChecker(HttpClient http, Func<string?> feedUrl, Func<TimeSpan>? timeout = null)
    {
        _http = http;
        _feedUrl = feedUrl;
        _timeout = timeout ?? (() => TimeSpan.FromSeconds(15));
    }

    public async Task<UpdateCheckResult> CheckAsync(string currentVersion, CancellationToken ct)
    {
        var feed = _feedUrl()?.Trim();
        if (string.IsNullOrEmpty(feed))
            return new UpdateCheckResult(UpdateStatus.NotConfigured, "Nenhum endereço de atualizações foi configurado.");
        if (!IsAllowedUrl(feed))
            return new UpdateCheckResult(UpdateStatus.Failed, "O endereço de atualizações precisa usar HTTPS.");
        if (!TryParseVersion(currentVersion, out var current))
            return new UpdateCheckResult(UpdateStatus.Failed, "Não foi possível identificar a versão atual.");

        string json;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_timeout());
            using var response = await _http.GetAsync(feed, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
                return new UpdateCheckResult(UpdateStatus.Failed, $"O servidor de atualizações respondeu HTTP {(int)response.StatusCode}.");
            if (response.Content.Headers.ContentLength > MaxManifestBytes)
                return new UpdateCheckResult(UpdateStatus.Failed, "O manifesto de atualização é grande demais.");
            json = await response.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            if (json.Length > MaxManifestBytes)
                return new UpdateCheckResult(UpdateStatus.Failed, "O manifesto de atualização é grande demais.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new UpdateCheckResult(UpdateStatus.Failed, "Tempo esgotado ao verificar atualizações.");
        }
        catch (HttpRequestException)
        {
            return new UpdateCheckResult(UpdateStatus.Failed, "Falha de rede ao verificar atualizações.");
        }

        if (!TryParseManifest(json, out var manifest, out var error))
            return new UpdateCheckResult(UpdateStatus.Failed, error);

        TryParseVersion(manifest.Version, out var latest);
        return latest > current
            ? new UpdateCheckResult(UpdateStatus.Available, $"Nova versão disponível: {manifest.Version}.", manifest)
            : new UpdateCheckResult(UpdateStatus.UpToDate, "Você já está na versão mais recente.", manifest);
    }

    /// <summary>
    /// Baixa o instalador para <paramref name="directory"/> e confere o SHA-256. O nome do arquivo é fixo (derivado da
    /// versão), nunca vem da URL. Em caso de divergência o arquivo é apagado e a falha é reportada.
    /// </summary>
    public async Task<string> DownloadAsync(UpdateManifest manifest, string directory, IProgress<double>? progress, CancellationToken ct)
    {
        if (!TryParseVersion(manifest.Version, out _) || !IsAllowedUrl(manifest.Url) || !Sha256Hex.IsMatch(manifest.Sha256 ?? ""))
            throw new InvalidOperationException("O manifesto de atualização é inválido.");

        Directory.CreateDirectory(directory);
        var safeVersion = Regex.Replace(manifest.Version, "[^0-9A-Za-z.+-]", "_");
        var finalPath = Path.Combine(directory, $"QuickTranslate-Setup-{safeVersion}.exe");
        var tempPath = finalPath + ".part";

        try
        {
            using var response = await _http.GetAsync(manifest.Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
                throw new InvalidOperationException($"O download respondeu HTTP {(int)response.StatusCode}.");

            var total = response.Content.Headers.ContentLength ?? manifest.Size;
            if (total > MaxInstallerBytes)
                throw new InvalidOperationException("O instalador é maior que o limite permitido.");

            using var hash = SHA256.Create();
            long received = 0;
            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var target = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    received += read;
                    if (received > MaxInstallerBytes)
                        throw new InvalidOperationException("O instalador é maior que o limite permitido.");
                    hash.TransformBlock(buffer, 0, read, null, 0);
                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    if (total > 0) progress?.Report((double)received / total.Value);
                }

                hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            }

            var actual = Convert.ToHexString(hash.Hash!);
            if (!actual.Equals(manifest.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("O hash SHA-256 do arquivo baixado não confere com o do manifesto. O arquivo foi descartado.");

            File.Move(tempPath, finalPath, overwrite: true);
            return finalPath;
        }
        catch
        {
            try { File.Delete(tempPath); } catch (IOException) { /* arquivo em uso: ignora */ }
            throw;
        }
    }

    /// <summary>HTTPS sempre; HTTP apenas para loopback (testes e desenvolvimento).</summary>
    internal static bool IsAllowedUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) &&
        (u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback));

    /// <summary>Aceita "1.2.3", "v1.2.3", "1.2.3-beta.1" e "1.2.3+build" (sufixos são ignorados na comparação).</summary>
    public static bool TryParseVersion(string? text, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(text)) return false;
        var core = text.Trim().TrimStart('v', 'V').Split('-', '+')[0];
        if (!Version.TryParse(core, out var parsed) || parsed.Major < 0) return false;
        version = new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0), Math.Max(parsed.Revision, 0));
        return true;
    }

    internal static bool TryParseManifest(string json, out UpdateManifest manifest, out string error)
    {
        manifest = null!;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            string? Str(string name) => root.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

            var version = Str("version");
            var url = Str("url");
            var sha = Str("sha256");
            if (!TryParseVersion(version, out _)) { error = "O manifesto não tem uma versão válida."; return false; }
            if (url == null || !IsAllowedUrl(url)) { error = "O manifesto não tem um endereço de download HTTPS válido."; return false; }
            if (sha == null || !Sha256Hex.IsMatch(sha)) { error = "O manifesto não tem um hash SHA-256 válido."; return false; }

            long? size = root.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out var n) ? n : null;
            manifest = new UpdateManifest(version!.Trim().TrimStart('v', 'V'), url, sha.ToLower(CultureInfo.InvariantCulture), size, Str("notes"));
            error = string.Empty;
            return true;
        }
        catch (JsonException)
        {
            error = "O manifesto de atualização não é um JSON válido.";
            return false;
        }
    }
}
