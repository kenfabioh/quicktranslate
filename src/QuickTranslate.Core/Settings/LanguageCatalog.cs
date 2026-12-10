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
}
