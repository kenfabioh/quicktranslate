namespace QuickTranslate.Core.Diagnostics;

/// <summary>
/// Log de diagnóstico. REGRA: nunca receber conteúdo de mensagens do usuário (texto original
/// ou traduzido). Apenas metadados: tamanhos, ids de motores, durações, tipos de erro.
/// </summary>
public interface ILog
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? exception = null);
}

public sealed class NullLog : ILog
{
    public static readonly NullLog Instance = new();
    public void Info(string message) { }
    public void Warn(string message) { }
    public void Error(string message, Exception? exception = null) { }
}
