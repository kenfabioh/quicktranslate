using System.IO.Compression;

namespace QuickTranslate.Core.Installation;

public sealed record InstallOptions(string TargetDirectory, string Version, bool DesktopShortcut);

public sealed record UninstallEntry(string DisplayName, string DisplayVersion, string Publisher, string InstallLocation,
    string DisplayIcon, string UninstallCommand, long EstimatedSizeKb);

/// <summary>Operações do Windows de que o instalador precisa (registro, atalhos, processos). Substituível em testes.</summary>
public interface IInstallEnvironment
{
    string StartMenuDirectory { get; }
    string DesktopDirectory { get; }

    /// <summary>True se o aplicativo instalado em <paramref name="installDirectory"/> está em execução.</summary>
    bool IsAppRunning(string installDirectory);

    void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory, string description, string arguments = "");
    void WriteUninstallEntry(UninstallEntry entry);
    void RemoveUninstallEntry();

    /// <summary>Remove a inicialização com o Windows (HKCU\...\Run) criada pelo aplicativo.</summary>
    void RemoveAutostart();
}

public sealed class InstallException : Exception
{
    public InstallException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>
/// Instalação por usuário (sem administrador): extrai o pacote em uma pasta do perfil do usuário, cria atalhos e a
/// entrada de desinstalação em HKCU. Proteções: sem "zip slip", limite de tamanho, troca da pasta com reversão.
/// </summary>
public sealed class InstallEngine
{
    public const string AppExecutable = "QuickTranslate.exe";
    public const string SetupFileName = "Setup.exe";
    public const string ShortcutName = "QuickTranslate.lnk";
    public const long MaxExtractedBytes = 1024L * 1024 * 1024;

    private readonly IInstallEnvironment _env;

    public InstallEngine(IInstallEnvironment env)
    {
        _env = env;
    }

    /// <summary>Pasta padrão da instalação por usuário: %LOCALAPPDATA%\Programs\QuickTranslate.</summary>
    public static string DefaultInstallDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "QuickTranslate");

    public void Install(Stream payloadZip, InstallOptions options, string setupExePath)
    {
        var target = ValidateTarget(options.TargetDirectory);
        if (_env.IsAppRunning(target))
            throw new InstallException("O QuickTranslate está em execução. Feche-o (ícone da bandeja → Sair) e tente novamente.");

        var staging = target + ".novo";
        var backup = target + ".antigo";
        SafeDelete(staging);
        SafeDelete(backup);

        try
        {
            Extract(payloadZip, staging);
            if (!File.Exists(Path.Combine(staging, AppExecutable)))
                throw new InstallException($"O pacote de instalação está incompleto ({AppExecutable} não encontrado).");

            if (!string.IsNullOrEmpty(setupExePath) && File.Exists(setupExePath))
                File.Copy(setupExePath, Path.Combine(staging, SetupFileName), overwrite: true);

            var hadPrevious = Directory.Exists(target);
            try
            {
                if (hadPrevious) Directory.Move(target, backup);
                Directory.Move(staging, target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Reverte: mantém a versão anterior intacta.
                if (hadPrevious && !Directory.Exists(target) && Directory.Exists(backup)) Directory.Move(backup, target);
                throw new InstallException("Não foi possível substituir os arquivos (algum arquivo está em uso?).", ex);
            }

            SafeDelete(backup);
        }
        catch
        {
            SafeDelete(staging);
            throw;
        }

        var exe = Path.Combine(target, AppExecutable);
        _env.CreateShortcut(Path.Combine(_env.StartMenuDirectory, ShortcutName), exe, target, "QuickTranslate — tradutor por atalho global");
        var desktopLink = Path.Combine(_env.DesktopDirectory, ShortcutName);
        if (options.DesktopShortcut) _env.CreateShortcut(desktopLink, exe, target, "QuickTranslate — tradutor por atalho global");
        else SafeDeleteFile(desktopLink);

        var size = Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        _env.WriteUninstallEntry(new UninstallEntry(
            "QuickTranslate", options.Version, "QuickTranslate", target, exe,
            $"\"{Path.Combine(target, SetupFileName)}\" /uninstall", size / 1024));
    }

    /// <summary>
    /// Remove atalhos, registro e arquivos. O próprio Setup.exe (em execução) não pode ser apagado aqui; o caminho da
    /// pasta é devolvido para que o chamador agende a remoção final depois de encerrar.
    /// </summary>
    public string Uninstall(string installDirectory, bool removeUserData, string userDataDirectory)
    {
        var target = ValidateTarget(installDirectory);
        if (_env.IsAppRunning(target))
            throw new InstallException("O QuickTranslate está em execução. Feche-o (ícone da bandeja → Sair) e tente novamente.");

        SafeDeleteFile(Path.Combine(_env.StartMenuDirectory, ShortcutName));
        SafeDeleteFile(Path.Combine(_env.DesktopDirectory, ShortcutName));
        _env.RemoveAutostart();
        _env.RemoveUninstallEntry();

        if (Directory.Exists(target))
        {
            foreach (var file in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories))
            {
                if (string.Equals(Path.GetFileName(file), SetupFileName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetDirectoryName(file), target, StringComparison.OrdinalIgnoreCase))
                    continue;
                SafeDeleteFile(file);
            }

            foreach (var dir in Directory.EnumerateDirectories(target, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
                SafeDelete(dir);
        }

        if (removeUserData && !string.IsNullOrWhiteSpace(userDataDirectory))
            SafeDelete(Path.GetFullPath(userDataDirectory));

        return target;
    }

    /// <summary>Recusa pastas perigosas (raiz de disco, Windows, Arquivos de Programas, perfil inteiro).</summary>
    internal static string ValidateTarget(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory))
            throw new InstallException("Escolha uma pasta de instalação válida (caminho completo).");

        var full = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (Path.GetPathRoot(full)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Equals(full, StringComparison.OrdinalIgnoreCase) == true)
            throw new InstallException("Não instale na raiz de um disco. Escolha uma subpasta.");

        string[] forbidden =
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        foreach (var f in forbidden.Where(f => !string.IsNullOrEmpty(f)))
        {
            if (full.Equals(f.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                throw new InstallException("Escolha uma subpasta dedicada para o QuickTranslate.");
        }

        return full;
    }

    private static void Extract(Stream zipStream, string destination)
    {
        Directory.CreateDirectory(destination);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        long total = 0;

        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: true);
        foreach (var entry in archive.Entries)
        {
            var path = Path.GetFullPath(Path.Combine(destination, entry.FullName));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InstallException("O pacote de instalação contém um caminho inválido e foi recusado.");

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(path);
                continue;
            }

            total += entry.Length;
            if (total > MaxExtractedBytes)
                throw new InstallException("O pacote de instalação é maior que o limite permitido.");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            entry.ExtractToFile(path, overwrite: true);
        }
    }

    private static void SafeDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Melhor esforço (arquivo em uso): o chamador trata sobras.
        }
    }

    private static void SafeDeleteFile(string file)
    {
        try
        {
            if (File.Exists(file)) File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Melhor esforço.
        }
    }
}
