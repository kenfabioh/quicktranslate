using System.Text.Json;
using System.Text.Json.Serialization;
using QuickTranslate.Core.Diagnostics;

namespace QuickTranslate.Core.Settings;

/// <summary>Carrega e salva <see cref="AppSettings"/> em JSON, com escrita atômica e recuperação de arquivo corrompido.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    private readonly object _gate = new();
    private readonly ILog _log;

    public SettingsStore(string path, ILog? log = null)
    {
        FilePath = path;
        _log = log ?? NullLog.Instance;
        Current = new AppSettings();
    }

    public string FilePath { get; }

    public AppSettings Current { get; private set; }

    /// <summary>True se o carregamento precisou descartar um arquivo inválido.</summary>
    public bool RecoveredFromCorruption { get; private set; }

    /// <summary>Variável de ambiente que redireciona a pasta de dados (modo portátil e testes).</summary>
    public const string DataDirEnvVar = "QUICKTRANSLATE_DATA_DIR";

    public static string DefaultDirectory =>
        Environment.GetEnvironmentVariable(DataDirEnvVar) is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuickTranslate");

    public static string DefaultPath => Path.Combine(DefaultDirectory, "settings.json");

    public AppSettings Load()
    {
        lock (_gate)
        {
            RecoveredFromCorruption = false;
            if (!File.Exists(FilePath))
            {
                Current = new AppSettings();
                Current.Normalize();
                return Current;
            }

            try
            {
                var json = File.ReadAllText(FilePath);
                Current = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                _log.Error("Arquivo de configurações inválido; usando padrões e preservando uma cópia.", ex);
                RecoveredFromCorruption = true;
                TryBackupCorruptFile();
                Current = new AppSettings();
            }

            Current.Normalize();
            return Current;
        }
    }

    public void Save()
    {
        lock (_gate)
        {
            Current.Normalize();
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(Current, JsonOptions));
            if (File.Exists(FilePath))
                File.Replace(tmp, FilePath, null);
            else
                File.Move(tmp, FilePath);
        }
    }

    private void TryBackupCorruptFile()
    {
        try
        {
            File.Copy(FilePath, FilePath + ".corrompido", overwrite: true);
        }
        catch
        {
            // Melhor esforço.
        }
    }
}
