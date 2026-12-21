using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using QuickTranslate.Core.Installation;

namespace QuickTranslate.Setup;

/// <summary>Implementação Windows do ambiente de instalação: tudo em HKCU e em pastas do usuário (sem administrador).</summary>
internal sealed class WindowsInstallEnvironment : IInstallEnvironment
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\QuickTranslate";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public string StartMenuDirectory => Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    public string DesktopDirectory => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    public bool IsAppRunning(string installDirectory)
    {
        var exe = Path.GetFullPath(Path.Combine(installDirectory, InstallEngine.AppExecutable));
        foreach (var p in Process.GetProcessesByName("QuickTranslate"))
        {
            try
            {
                if (string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                // Sem acesso ao módulo (processo de outro usuário/elevado): não é o nosso.
            }
            finally
            {
                p.Dispose();
            }
        }

        return false;
    }

    public void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory, string description, string arguments = "")
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell indisponível.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic link = shell.CreateShortcut(shortcutPath);
            link.TargetPath = targetPath;
            link.WorkingDirectory = workingDirectory;
            link.Description = description;
            link.Arguments = arguments;
            link.IconLocation = targetPath + ",0";
            link.Save();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    public void WriteUninstallEntry(UninstallEntry e)
    {
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", e.DisplayName);
        key.SetValue("DisplayVersion", e.DisplayVersion);
        key.SetValue("Publisher", e.Publisher);
        key.SetValue("InstallLocation", e.InstallLocation);
        key.SetValue("DisplayIcon", e.DisplayIcon);
        key.SetValue("UninstallString", e.UninstallCommand);
        key.SetValue("EstimatedSize", (int)Math.Min(e.EstimatedSizeKb, int.MaxValue), RegistryValueKind.DWord);
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    public void RemoveUninstallEntry() => Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);

    public void RemoveAutostart()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        key?.DeleteValue("QuickTranslate", throwOnMissingValue: false);
    }
}
