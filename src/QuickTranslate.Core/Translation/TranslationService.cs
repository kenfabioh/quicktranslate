using System.Diagnostics;
using QuickTranslate.Core.Diagnostics;
using QuickTranslate.Core.Protection;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.Core.Translation;

/// <param name="Source">Idioma de origem ("auto" para detectar).</param>
/// <param name="EnabledEngineIds">Motores habilitados, em ordem de prioridade (o primeiro é tentado antes).</param>
/// <param name="HasConsent">Indica se o usuário autorizou enviar texto ao motor (somente para motores externos).</param>
public sealed record TranslateOptions(
    string Source,
    string Target,
    IReadOnlyList<string> EnabledEngineIds,
    Func<string, bool> HasConsent,
    IReadOnlyList<string> GlossaryTerms,
    IReadOnlyList<GlossaryEntry>? GlossaryEntries = null);

public sealed record TranslationOutcome(
    string Text,
    string? EngineId,
    string? DetectedSourceLanguage,
    bool UsedSegmentedFallback,
    bool NothingToTranslate);

/// <summary>
/// Orquestra a tradução: protege conteúdo técnico, escolhe os motores habilitados (com consentimento),
/// faz fallback automático quando um motor falha e restaura o conteúdo protegido.
/// </summary>
public sealed class TranslationService
{
    private const int MaxSegmentedRequests = 24;

    private readonly Dictionary<string, ITranslationEngine> _engines;
    private readonly ILog _log;

    public TranslationService(IEnumerable<ITranslationEngine> engines, ILog? log = null)
    {
        _engines = engines.ToDictionary(e => e.Id, StringComparer.OrdinalIgnoreCase);
        _log = log ?? NullLog.Instance;
    }

    public IReadOnlyCollection<ITranslationEngine> Engines => _engines.Values;

    public ITranslationEngine? Find(string id) => _engines.GetValueOrDefault(id);

    public async Task<TranslationOutcome> TranslateAsync(string text, TranslateOptions options, CancellationToken ct)
    {
        var protector = new ContentProtector(options.GlossaryTerms, options.GlossaryEntries);
        var content = protector.Protect(text);

        if (!content.HasTranslatableText)
        {
            // Só havia trechos protegidos; se algum é termo do glossário com tradução fixa, aplica-a sem chamar motor.
            var onlyGlossary = content.Pieces.Any(p => p.Kind == ProtectedKind.GlossaryTranslation)
                ? content.Restore(content.Text) : null;
            return onlyGlossary != null
                ? new TranslationOutcome(onlyGlossary, null, null, false, false)
                : new TranslationOutcome(text, null, null, false, true);
        }

        var candidates = new List<ITranslationEngine>();
        ITranslationEngine? needsConsent = null;
        ITranslationEngine? unconfigured = null;
        foreach (var id in options.EnabledEngineIds)
        {
            if (!_engines.TryGetValue(id, out var engine)) continue;
            if (!engine.IsConfigured)
            {
                _log.Info($"Motor {engine.Id} ignorado: ainda não configurado.");
                unconfigured ??= engine;
                continue;
            }

            if (engine.RequiresExternalService && !options.HasConsent(engine.Id))
            {
                needsConsent ??= engine;
                continue;
            }

            candidates.Add(engine);
        }

        if (candidates.Count == 0)
        {
            if (needsConsent != null)
                throw new ConsentRequiredException(needsConsent.Id, needsConsent.DisplayName, needsConsent.PrivacyNote);
            if (unconfigured != null)
                throw new NoEngineAvailableException($"O motor \"{unconfigured.DisplayName}\" ainda não foi configurado. {unconfigured.ConfigurationHint}");
            throw new NoEngineAvailableException();
        }

        var failures = new List<string>();
        foreach (var engine in candidates)
        {
            ct.ThrowIfCancellationRequested();
            var sw = Stopwatch.StartNew();
            try
            {
                var outcome = await TranslateWithEngineAsync(engine, text, content, options, ct).ConfigureAwait(false);
                _log.Info($"Tradução concluída: motor={engine.Id}, entrada={text.Length} car., saída={outcome.Text.Length} car., " +
                          $"protegidos={content.ProtectedCount}, segmentado={outcome.UsedSegmentedFallback}, {sw.ElapsedMilliseconds} ms");
                return outcome;
            }
            catch (TranslationException ex)
            {
                _log.Warn($"Motor {engine.Id} falhou: {ex.Message} (temporário={ex.IsTransient}); tentando o próximo, se houver.");
                failures.Add($"{engine.DisplayName}: {ex.Message}");
            }
        }

        throw new AllEnginesFailedException(failures);
    }

    private async Task<TranslationOutcome> TranslateWithEngineAsync(
        ITranslationEngine engine, string original, ProtectedContent content, TranslateOptions options, CancellationToken ct)
    {
        var request = new TranslationRequest(content.Text, options.Source, options.Target);
        var result = await engine.TranslateAsync(request, ct).ConfigureAwait(false);

        var restored = content.Restore(result.Text);
        if (restored != null)
            return new TranslationOutcome(restored, engine.Id, result.DetectedSourceLanguage, false, false);

        // O motor alterou/perdeu marcadores: traduz apenas os trechos livres, um a um.
        _log.Warn($"Motor {engine.Id} não preservou os marcadores de proteção; usando tradução por segmentos.");
        return await TranslateSegmentedAsync(engine, content, options, ct).ConfigureAwait(false);
    }

    private static async Task<TranslationOutcome> TranslateSegmentedAsync(
        ITranslationEngine engine, ProtectedContent content, TranslateOptions options, CancellationToken ct)
    {
        var toTranslate = content.Pieces.Count(p => !p.IsProtected && p.Text.Any(char.IsLetter));
        if (toTranslate > MaxSegmentedRequests)
            throw new TranslationException(engine.Id,
                "O texto tem trechos protegidos demais para traduzir por segmentos com segurança.");

        var sb = new System.Text.StringBuilder();
        string? detected = null;
        foreach (var piece in content.Pieces)
        {
            if (piece.IsProtected || !piece.Text.Any(char.IsLetter))
            {
                sb.Append(piece.Output);
                continue;
            }

            var r = await engine.TranslateAsync(new TranslationRequest(piece.Text, options.Source, options.Target), ct)
                .ConfigureAwait(false);
            sb.Append(r.Text);
            detected ??= r.DetectedSourceLanguage;
        }

        return new TranslationOutcome(sb.ToString(), engine.Id, detected, true, false);
    }
}
