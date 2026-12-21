namespace QuickTranslate.Core.Settings;

public sealed record LanguageInfo(string Code, string Name)
{
    public override string ToString() => Name;
}

public static class LanguageCatalog
{
    public const string Auto = "auto";

    /// <summary>Idiomas suportados como alvo/origem (códigos compatíveis com a maioria dos motores).</summary>
    public static IReadOnlyList<LanguageInfo> Targets { get; } = new LanguageInfo[]
    {
        new("pt", "Português"),
        new("en", "Inglês"),
        new("es", "Espanhol"),
        new("fr", "Francês"),
        new("de", "Alemão"),
        new("it", "Italiano"),
        new("nl", "Holandês"),
        new("pl", "Polonês"),
        new("ru", "Russo"),
        new("uk", "Ucraniano"),
        new("tr", "Turco"),
        new("ar", "Árabe"),
        new("hi", "Hindi"),
        new("ja", "Japonês"),
        new("ko", "Coreano"),
        new("zh-CN", "Chinês (simplificado)"),
    };

    public static IReadOnlyList<LanguageInfo> Sources { get; } =
        new[] { new LanguageInfo(Auto, "Detectar automaticamente") }.Concat(Targets).ToArray();

    public static string NameOf(string code) =>
        Sources.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase))?.Name ?? code;

    /// <summary>Código do idioma sem região, em minúsculas ("pt-BR" → "pt", "zh-CN" → "zh").</summary>
    public static string BaseCode(string? code) =>
        (code ?? string.Empty).Split('-', '_')[0].Trim().ToLowerInvariant();

    /// <summary>True se os dois códigos se referem ao mesmo idioma (ignora a região).</summary>
    public static bool SameLanguage(string? a, string? b) =>
        BaseCode(a).Length > 0 && BaseCode(a) == BaseCode(b);

    /// <summary>Nome do idioma em inglês (usado em instruções para modelos de linguagem).</summary>
    public static string EnglishNameOf(string code) => BaseCode(code) switch
    {
        "pt" => "Portuguese",
        "en" => "English",
        "es" => "Spanish",
        "fr" => "French",
        "de" => "German",
        "it" => "Italian",
        "nl" => "Dutch",
        "pl" => "Polish",
        "ru" => "Russian",
        "uk" => "Ukrainian",
        "tr" => "Turkish",
        "ar" => "Arabic",
        "hi" => "Hindi",
        "ja" => "Japanese",
        "ko" => "Korean",
        "zh" => "Chinese",
        _ => code,
    };
}
