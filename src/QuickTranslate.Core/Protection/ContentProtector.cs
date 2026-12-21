using System.Text;
using System.Text.RegularExpressions;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.Core.Protection;

public enum ProtectedKind
{
    CodeBlock,
    InlineCode,
    /// <summary>Comando de shell (Linux/PowerShell/cmd) em texto corrido.</summary>
    Command,
    Url,
    DiscordEntity,
    Email,
    WindowsPath,
    IpAddress,
    UnixPath,
    FileName,
    GlossaryTerm,
    /// <summary>Termo do glossário com tradução personalizada (substituído pela tradução fixa).</summary>
    GlossaryTranslation,
    Emoji,
    MarkdownMarker,
}

/// <summary>Posição do marcador Markdown em relação ao texto que ele envolve.</summary>
public enum MarkerAffinity
{
    None,
    Opening,
    Closing,
}

internal readonly record struct Span(int Start, int Length, ProtectedKind Kind, MarkerAffinity Affinity = MarkerAffinity.None, string? Replacement = null)
{
    public int End => Start + Length;
}

/// <summary>
/// Localiza trechos que NÃO devem ser traduzidos (URLs, menções do Discord, código, emojis,
/// caminhos, IPs, nomes de arquivo, termos do glossário e marcadores Markdown) e os substitui por
/// marcadores <c>[[QT0]]</c> que o motor de tradução tende a preservar.
/// </summary>
public sealed class ContentProtector
{
    // ---- Padrões ------------------------------------------------------------------------------
    private static readonly Regex CodeBlock = new(@"```[\s\S]*?(?:```|\z)", RegexOptions.Compiled);
    private static readonly Regex InlineCode = new(@"``[^\r\n]+?``|`[^`\r\n]+`", RegexOptions.Compiled);

    private static readonly Regex Url = new(
        @"<(?:https?|ftp)://[^\s>]+>|(?:(?:https?|ftp)://|www\.)[^\s<>""'`]+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex DiscordEntity = new(
        @"<(?:@[!&]?|#)\d{5,}>|<a?:\w{2,}:\d{5,}>|<t:-?\d+(?::[a-zA-Z])?>|<id:(?:customize|browse|guide)>|(?<![\w@])@(?:everyone|here)\b|(?<![\w:]):[A-Za-z0-9_]{2,}:(?![\w:])",
        RegexOptions.Compiled);

    private static readonly Regex Email = new(@"\b[\w.+-]+@[\w-]+(?:\.[\w-]+)+\b", RegexOptions.Compiled);

    private static readonly Regex WindowsPath = new(
        @"""[A-Za-z]:\\[^""\r\n]*""|'[A-Za-z]:\\[^'\r\n]*'|(?<![\w])[A-Za-z]:\\[^\s""'<>|*?]*|\\\\[\w.$-]+\\[^\s""'<>|*?]*|%[A-Za-z_][\w]*%(?:\\[^\s""'<>|*?]*)?",
        RegexOptions.Compiled);

    private static readonly Regex IpAddress = new(
        @"\b(?:\d{1,3}\.){3}\d{1,3}(?:/\d{1,2})?(?::\d{1,5})?\b|(?<![\w:])(?:[0-9A-Fa-f]{0,4}:){2,7}[0-9A-Fa-f]{1,4}(?![\w:])",
        RegexOptions.Compiled);

    private static readonly Regex UnixPath = new(
        @"(?<![\w/.:~-])(?:~|\.{1,2})/[\w.@+~/-]+|(?<![\w/.:~-])~(?![\w/])|(?<![\w/.:~-])/(?:[\w.@+~-]+/)+[\w.@+~-]*",
        RegexOptions.Compiled);

    private static readonly Regex FileName = new(
        @"(?<![\w.\\/-])[\w][\w.-]*\.(?:txt|log|md|json|jsonl|xml|ya?ml|toml|ini|cfg|conf|csv|tsv|sql|sh|bash|zsh|ps1|psm1|psd1|bat|cmd|exe|dll|msi|sys|zip|rar|7z|tar|gz|tgz|iso|img|bin|py|pyc|js|mjs|ts|jsx|tsx|cs|csproj|sln|slnx|java|kt|go|rs|c|cpp|h|hpp|rb|php|html?|css|scss|vue|pdf|docx?|xlsx?|pptx?|png|jpe?g|gif|webp|svg|ico|mp3|mp4|mkv|avi|wav|ogg|webm|env|lock|pem|key|crt|cer|pfx|vhdx?|vmdk|ova|deb|rpm|apk|jar|war|dmp)(?![\w])",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private const string EmojiCore =
        @"(?:[\uD83C-\uD83E][\uDC00-\uDFFF]|[©®‼⁉™ℹ←-⇿⌚-⏿Ⓜ■-➿⤴⤵⬅-⭕〰〽㊗㊙])️?";

    private static readonly Regex Emoji = new(
        @"[0-9#*]️?⃣|" + EmojiCore + @"(?:‍" + EmojiCore + @")*",
        RegexOptions.Compiled);

    // Marcadores Markdown ---------------------------------------------------------------------
    private static readonly Regex LinePrefix = new(
        @"(?m)^[ \t]*(?:(?:>[ \t]?)+|#{1,6}[ \t]+|-#[ \t]+|[-*+][ \t]+|\d{1,3}[.)][ \t]+)",
        RegexOptions.Compiled);

    private static readonly (string Symbol, Regex Pattern)[] PairedMarkers =
    {
        ("**", new Regex(@"\*\*", RegexOptions.Compiled)),
        ("__", new Regex(@"__", RegexOptions.Compiled)),
        ("~~", new Regex(@"~~", RegexOptions.Compiled)),
        ("||", new Regex(@"\|\|", RegexOptions.Compiled)),
    };

    private static readonly Regex SingleStar = new(
        @"(?<open>(?<![\w*])\*(?=[^\s*]))|(?<close>(?<=[^\s*])\*(?![\w*]))", RegexOptions.Compiled);

    private static readonly Regex SingleUnderscore = new(
        @"(?<open>(?<![\w_])_(?=[^\s_]))|(?<close>(?<=[^\s_])_(?![\w_]))", RegexOptions.Compiled);

    private readonly IReadOnlyList<Regex> _glossary;
    private readonly IReadOnlyList<(Regex Pattern, string Translation)> _replacements;

    public ContentProtector(IEnumerable<string>? glossaryTerms = null, IEnumerable<GlossaryEntry>? glossaryEntries = null)
    {
        _replacements = (glossaryEntries ?? Array.Empty<GlossaryEntry>())
            .Where(e => e != null && !string.IsNullOrWhiteSpace(e.Term) && e.Translation != null)
            .GroupBy(e => e.Term.Trim(), StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderByDescending(e => e.Term.Trim().Length)
            .Select(e => (new Regex(@"(?<![\w])" + Regex.Escape(e.Term.Trim()) + @"(?![\w])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), e.Translation.Trim()))
            .ToList();

        _glossary = (glossaryTerms ?? Array.Empty<string>())
            .Select(t => t?.Trim() ?? string.Empty)
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(t => t.Length)
            .Select(t => new Regex(@"(?<![\w])" + Regex.Escape(t) + @"(?![\w])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            .ToList();
    }

    public ProtectedContent Protect(string text)
    {
        if (string.IsNullOrEmpty(text))
            return ProtectedContent.Build(text ?? string.Empty, Array.Empty<Span>());

        var candidates = new List<(Span Span, int Priority)>();

        void Collect(Regex regex, ProtectedKind kind, int priority, Func<Match, (int Start, int Length)>? adjust = null)
        {
            foreach (Match m in regex.Matches(text))
            {
                var (start, length) = adjust?.Invoke(m) ?? (m.Index, m.Length);
                if (length <= 0) continue;
                candidates.Add((new Span(start, length, kind), priority));
            }
        }

        Collect(CodeBlock, ProtectedKind.CodeBlock, 0);
        Collect(InlineCode, ProtectedKind.InlineCode, 1);
        foreach (var (cmdStart, cmdLength) in CommandDetector.Find(text))
            candidates.Add((new Span(cmdStart, cmdLength, ProtectedKind.Command), 1));
        Collect(Url, ProtectedKind.Url, 2, m => (m.Index, TrimTrailingPunctuation(m.Value, m.Index, out var len) ? len : m.Length));
        Collect(DiscordEntity, ProtectedKind.DiscordEntity, 3);
        Collect(Email, ProtectedKind.Email, 4);
        Collect(WindowsPath, ProtectedKind.WindowsPath, 5, m => (m.Index, TrimTrailingPunctuation(m.Value, m.Index, out var len) ? len : m.Length));
        Collect(IpAddress, ProtectedKind.IpAddress, 6);
        Collect(UnixPath, ProtectedKind.UnixPath, 7, m => (m.Index, TrimTrailingPunctuation(m.Value, m.Index, out var len) ? len : m.Length));
        Collect(FileName, ProtectedKind.FileName, 8);
        foreach (var (pattern, translation) in _replacements)
        {
            foreach (Match m in pattern.Matches(text))
                candidates.Add((new Span(m.Index, m.Length, ProtectedKind.GlossaryTranslation, MarkerAffinity.None,
                    MatchCase(m.Value, translation)), 8));
        }

        foreach (var g in _glossary) Collect(g, ProtectedKind.GlossaryTerm, 9);
        Collect(Emoji, ProtectedKind.Emoji, 10);

        var accepted = ResolveOverlaps(candidates);

        // Marcadores Markdown só valem fora de trechos já protegidos.
        var markers = CollectMarkers(text, accepted);
        accepted.AddRange(markers);
        accepted.Sort((a, b) => a.Start.CompareTo(b.Start));

        return ProtectedContent.Build(text, accepted);
    }

    /// <summary>Adapta a caixa da tradução fixa à do original ("Servidor" → "Server", "API" → "API").</summary>
    private static string MatchCase(string original, string translation)
    {
        if (translation.Length == 0 || original.Length == 0) return translation;
        if (original.Length > 1 && original.All(c => !char.IsLetter(c) || char.IsUpper(c)) && original.Any(char.IsLetter))
            return translation.ToUpperInvariant();
        if (char.IsUpper(original[0]) && char.IsLower(translation[0]))
            return char.ToUpperInvariant(translation[0]) + translation[1..];
        return translation;
    }

    private static List<Span> ResolveOverlaps(List<(Span Span, int Priority)> candidates)
    {
        var accepted = new List<Span>();
        foreach (var (span, _) in candidates
                     .OrderBy(c => c.Priority)
                     .ThenByDescending(c => c.Span.Length)
                     .ThenBy(c => c.Span.Start))
        {
            if (!accepted.Any(a => span.Start < a.End && a.Start < span.End))
                accepted.Add(span);
        }

        return accepted;
    }

    private static List<Span> CollectMarkers(string text, List<Span> taken)
    {
        var markers = new List<Span>();
        bool Free(int start, int length) => !taken.Any(a => start < a.End && a.Start < start + length)
                                           && !markers.Any(a => start < a.End && a.Start < start + length);

        foreach (Match m in LinePrefix.Matches(text))
        {
            if (m.Length > 0 && Free(m.Index, m.Length))
                markers.Add(new Span(m.Index, m.Length, ProtectedKind.MarkdownMarker));
        }

        foreach (var (_, pattern) in PairedMarkers)
        {
            var open = true;
            foreach (Match m in pattern.Matches(text))
            {
                if (!Free(m.Index, m.Length)) continue;
                markers.Add(new Span(m.Index, m.Length, ProtectedKind.MarkdownMarker,
                    open ? MarkerAffinity.Opening : MarkerAffinity.Closing));
                open = !open;
            }
        }

        foreach (var pattern in new[] { SingleStar, SingleUnderscore })
        {
            foreach (Match m in pattern.Matches(text))
            {
                if (!Free(m.Index, m.Length)) continue;
                markers.Add(new Span(m.Index, m.Length, ProtectedKind.MarkdownMarker,
                    m.Groups["open"].Success ? MarkerAffinity.Opening : MarkerAffinity.Closing));
            }
        }

        return markers;
    }

    /// <summary>Remove pontuação final que provavelmente pertence à frase, não ao trecho protegido.</summary>
    private static bool TrimTrailingPunctuation(string value, int _, out int newLength)
    {
        // Trechos entre aspas já têm delimitação explícita.
        if (value.Length > 1 && value[0] is '"' or '\'')
        {
            newLength = value.Length;
            return false;
        }

        var end = value.Length;
        while (end > 0)
        {
            var c = value[end - 1];
            if (c is '.' or ',' or ';' or ':' or '!' or '?' or '\'' or '"')
            {
                end--;
            }
            else if (c == ')' && value.AsSpan(0, end).Count('(') < value.AsSpan(0, end).Count(')'))
            {
                end--;
            }
            else
            {
                break;
            }
        }

        newLength = end;
        return end != value.Length;
    }
}

/// <summary>Um trecho do texto: protegido (não traduzir) ou traduzível.</summary>
public sealed record TextPiece(string Text, bool IsProtected, ProtectedKind? Kind = null, MarkerAffinity Affinity = MarkerAffinity.None, string? Replacement = null)
{
    /// <summary>O que entra no texto final: a tradução fixa do glossário, se houver; senão o próprio trecho.</summary>
    public string Output => Replacement ?? Text;
}

/// <summary>Resultado da proteção: texto com marcadores + informações para restaurar.</summary>
public sealed class ProtectedContent
{
    private readonly string _prefix;
    private readonly List<TextPiece> _pieces;
    private readonly List<TextPiece> _protectedPieces;

    private ProtectedContent(string original, string prefix, List<TextPiece> pieces)
    {
        Original = original;
        _prefix = prefix;
        _pieces = pieces;
        _protectedPieces = pieces.Where(p => p.IsProtected).ToList();
        Text = BuildMarkedText();
    }

    public string Original { get; }

    /// <summary>Texto com marcadores <c>[[QTn]]</c> no lugar dos trechos protegidos.</summary>
    public string Text { get; }

    public IReadOnlyList<TextPiece> Pieces => _pieces;

    public int ProtectedCount => _protectedPieces.Count;

    /// <summary>True se existe alguma letra fora dos trechos protegidos (ou seja, há o que traduzir).</summary>
    public bool HasTranslatableText => _pieces.Any(p => !p.IsProtected && p.Text.Any(char.IsLetter));

    internal static ProtectedContent Build(string text, IReadOnlyList<Span> spans)
    {
        var pieces = new List<TextPiece>();
        var pos = 0;
        foreach (var s in MergeAdjacent(spans))
        {
            if (s.Start > pos) pieces.Add(new TextPiece(text[pos..s.Start], false));
            pieces.Add(new TextPiece(text.Substring(s.Start, s.Length), true, s.Kind, s.Affinity, s.Replacement));
            pos = s.End;
        }

        if (pos < text.Length) pieces.Add(new TextPiece(text[pos..], false));

        var prefix = "QT";
        while (text.Contains("[[" + prefix, StringComparison.Ordinal)) prefix += "X";
        return new ProtectedContent(text, prefix, pieces);
    }

    private static IEnumerable<Span> MergeAdjacent(IReadOnlyList<Span> spans)
    {
        Span? current = null;
        foreach (var s in spans.OrderBy(s => s.Start))
        {
            if (current is { } c && c.End == s.Start &&
                c.Affinity == MarkerAffinity.None && s.Affinity == MarkerAffinity.None &&
                c.Replacement == null && s.Replacement == null && c.Kind == s.Kind)
            {
                current = c with { Length = c.Length + s.Length };
                continue;
            }

            if (current is { } done) yield return done;
            current = s;
        }

        if (current is { } last) yield return last;
    }

    private string Token(int index) => $"[[{_prefix}{index}]]";

    private string BuildMarkedText()
    {
        var sb = new StringBuilder();
        var i = 0;
        foreach (var p in _pieces)
            sb.Append(p.IsProtected ? Token(i++) : p.Text);
        return sb.ToString();
    }

    /// <summary>
    /// Restaura os trechos protegidos em <paramref name="translated"/>. Retorna null se algum
    /// marcador foi perdido, duplicado ou inventado pelo motor (o chamador deve usar a tradução
    /// por segmentos).
    /// </summary>
    public string? Restore(string translated)
    {
        var pattern = new Regex(@"\[\[\s*" + Regex.Escape(_prefix) + @"\s*(\d+)\s*\]\]", RegexOptions.IgnoreCase);
        var matches = pattern.Matches(translated);
        if (matches.Count != _protectedPieces.Count) return null;

        var seen = new HashSet<int>();
        foreach (Match m in matches)
        {
            if (!int.TryParse(m.Groups[1].Value, out var idx) || idx < 0 || idx >= _protectedPieces.Count || !seen.Add(idx))
                return null;
        }

        var sb = new StringBuilder();
        var pos = 0;
        foreach (Match m in matches)
        {
            var idx = int.Parse(m.Groups[1].Value);
            var piece = _protectedPieces[idx];
            var start = m.Index;
            var end = m.Index + m.Length;

            // O motor pode inserir espaços junto de marcadores Markdown ("** texto **"): remove-os.
            if (piece.Affinity == MarkerAffinity.Opening)
                while (end < translated.Length && translated[end] == ' ') end++;
            else if (piece.Affinity == MarkerAffinity.Closing)
                while (start > pos && translated[start - 1] == ' ') start--;

            if (start > pos) sb.Append(translated, pos, start - pos);
            sb.Append(piece.Output);
            pos = end;
        }

        sb.Append(translated, pos, translated.Length - pos);
        return sb.ToString();
    }
}
