using QuickTranslate.Core.Installation;

namespace QuickTranslate.Setup;

/// <summary>Argumentos: /uninstall, /silent, /dir=&lt;pasta&gt;, /desktop (atalho na área de trabalho), /removedata.</summary>
internal sealed record SetupArguments(bool Uninstall, bool Silent, string InstallDirectory, bool DesktopShortcut, bool RemoveData)
{
    public static SetupArguments Parse(IEnumerable<string> args)
    {
        bool uninstall = false, silent = false, desktop = false, removeData = false;
        var dir = InstallEngine.DefaultInstallDirectory();
        foreach (var raw in args)
        {
            var a = raw.Trim();
            if (a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)) uninstall = true;
            else if (a.Equals("/silent", StringComparison.OrdinalIgnoreCase)) silent = true;
            else if (a.Equals("/desktop", StringComparison.OrdinalIgnoreCase)) desktop = true;
            else if (a.Equals("/removedata", StringComparison.OrdinalIgnoreCase)) removeData = true;
            else if (a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase)) dir = a[5..].Trim('"');
        }

        return new SetupArguments(uninstall, silent, dir, desktop, removeData);
    }
}
