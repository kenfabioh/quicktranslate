using System.IO;
using System.Reflection;
using QuickTranslate.App.Services;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.App.ViewModels;

public sealed class AboutViewModel : PageViewModel
{
    public AboutViewModel(SettingsService settings) : base("Sobre", "", settings)
    {
    }

    public string Version
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
            var plus = v.IndexOf('+');
            return plus >= 0 ? v[..plus] : v;
        }
    }

    public string Runtime => System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
    public string SettingsPath => SettingsStore.DefaultPath;
    public string LogPath => Path.Combine(SettingsStore.DefaultDirectory, "quicktranslate.log");
    public string License => "Licença MIT";
}
