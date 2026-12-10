namespace QuickTranslate.Core.Translation;

/// <summary>
/// Divide textos longos em blocos com no máximo N caracteres, preferindo quebras de linha,
/// depois espaços. Cada bloco guarda o espaço em branco inicial/final original para que a
/// reconstrução preserve exatamente a formatação.
/// </summary>
internal static class TextChunker
{
    public readonly record struct Chunk(string Leading, string Content, string Trailing);

    public static IReadOnlyList<Chunk> Split(string text, int maxLength)
    {
        var result = new List<Chunk>();
        var pos = 0;
        while (pos < text.Length)
        {
            var remaining = text.Length - pos;
            var take = remaining;
            if (remaining > maxLength)
            {
                take = FindBreak(text, pos, maxLength);
            }

            var raw = text.Substring(pos, take);
            pos += take;

            var leadLen = 0;
            while (leadLen < raw.Length && char.IsWhiteSpace(raw[leadLen])) leadLen++;
            var trailLen = 0;
            while (trailLen < raw.Length - leadLen && char.IsWhiteSpace(raw[raw.Length - 1 - trailLen])) trailLen++;

            result.Add(new Chunk(
                raw[..leadLen],
                raw.Substring(leadLen, raw.Length - leadLen - trailLen),
                raw[(raw.Length - trailLen)..]));
        }

        return result;
    }

    private static int FindBreak(string text, int start, int maxLength)
    {
        var limit = start + maxLength;
        var nl = text.LastIndexOf('\n', limit - 1, maxLength);
        if (nl > start) return nl + 1 - start;
        foreach (var sep in new[] { ". ", "! ", "? ", " " })
        {
            var idx = text.LastIndexOf(sep, limit - 1, maxLength, StringComparison.Ordinal);
            if (idx > start) return idx + sep.Length - start;
        }

        // Sem ponto de quebra: evita cortar um par substituto (emoji) ao meio.
        var cut = maxLength;
        if (char.IsHighSurrogate(text[start + cut - 1])) cut--;
        return cut;
    }
}
