using System.Text;

namespace QuickTranslate.Core.Diagnostics;

/// <summary>Log em arquivo com rotação simples (1 MB, mantém o arquivo anterior como .1).</summary>
public sealed class FileLog : ILog
{
    private const long MaxBytes = 1_000_000;
    private readonly string _path;
    private readonly object _gate = new();

    public FileLog(string path)
    {
        _path = path;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    }

    public void Info(string message) => Write("INFO", message, null);
    public void Warn(string message) => Write("WARN", message, null);
    public void Error(string message, Exception? exception = null) => Write("ERRO", message, exception);

    private void Write(string level, string message, Exception? ex)
    {
        try
        {
            lock (_gate)
            {
                Rotate();
                var sb = new StringBuilder();
                sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append(' ').Append(level).Append(' ').Append(message);
                // Apenas tipo e mensagem da exceção (nunca o stack com dados do usuário).
                if (ex != null) sb.Append(" | ").Append(ex.GetType().Name).Append(": ").Append(ex.Message);
                sb.AppendLine();
                File.AppendAllText(_path, sb.ToString(), Encoding.UTF8);
            }
        }
        catch
        {
            // Logging nunca pode derrubar o aplicativo.
        }
    }

    private void Rotate()
    {
        var info = new FileInfo(_path);
        if (!info.Exists || info.Length < MaxBytes) return;
        var old = _path + ".1";
        if (File.Exists(old)) File.Delete(old);
        File.Move(_path, old);
    }
}
