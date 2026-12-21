using System.Windows;

namespace QuickTranslate.Setup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ThemeMode = ThemeMode.System;
        var args = SetupArguments.Parse(e.Args);

        if (args.Silent)
        {
            // Modo silencioso (automação/testes): sem janela; código de saída 0 = sucesso.
            Shutdown(SetupRunner.RunSilent(args));
            return;
        }

        new SetupWindow(args).Show();
    }
}
