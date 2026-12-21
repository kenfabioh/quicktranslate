using System.Diagnostics;
using System.IO;
using System.Reflection;
using QuickTranslate.Core.Installation;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.Setup;

internal static class SetupRunner
{
    public static string Version =>
        (Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+')[0];

    public static bool HasPayload => Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip") != null;

    /// <summary>Instala e devolve a mensagem de resultado; lança <see cref="InstallException"/> em caso de falha.</summary>
    public static void Install(SetupArguments args)
    {
        using var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")
            ?? throw new InstallException("Este Setup.exe não contém o pacote do aplicativo (gere-o com -p:BuildPayload=true).");
        var self = Environment.ProcessPath ?? string.Empty;
        new InstallEngine(new WindowsInstallEnvironment()).Install(payload, new InstallOptions(args.InstallDirectory, Version, args.DesktopShortcut), self);
    }

    public static void Uninstall(SetupArguments args, bool removeData)
    {
        var folder = new InstallEngine(new WindowsInstallEnvironment()).Uninstall(args.InstallDirectory, removeData, SettingsStore.DefaultDirectory);
        // O Setup.exe em execução não pode se apagar: um cmd remove a pasta alguns segundos depois da saída.
        var cmd = $"/c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"{folder}\"";
        Process.Start(new ProcessStartInfo("cmd.exe", cmd) { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
    }

    public static int RunSilent(SetupArguments args)
    {
        try
        {
            if (args.Uninstall) Uninstall(args with { InstallDirectory = CurrentInstallDirectory() }, args.RemoveData);
            else Install(args);
            return 0;
        }
        catch (InstallException)
        {
            return 1;
        }
    }

    /// <summary>Pasta de instalação atual, a partir de onde o próprio Setup.exe está (usada ao desinstalar).</summary>
    public static string CurrentInstallDirectory() =>
        Path.GetDirectoryName(Environment.ProcessPath) ?? InstallEngine.DefaultInstallDirectory();
}
