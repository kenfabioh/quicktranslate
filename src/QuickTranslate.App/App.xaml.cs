using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using QuickTranslate.App.Services;
using QuickTranslate.App.ViewModels;
using QuickTranslate.Core.Diagnostics;
using QuickTranslate.Core.Hotkeys;
using QuickTranslate.Core.Settings;
using QuickTranslate.Core.Translation;
using QuickTranslate.Core.Workflow;
using ThemeMode = QuickTranslate.Core.Settings.ThemeMode;

namespace QuickTranslate.App;

public partial class App : Application
{
    private const string MutexName = @"Local\QuickTranslate.SingleInstance";
    private const string ShowEventName = @"Local\QuickTranslate.Show";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private SettingsService _settings = null!;
    private ILog _log = NullLog.Instance;
    private OutgoingTranslationWorkflow _workflow = null!;
    private IUserNotifier _notifier = null!;
    private WindowsForegroundService _foreground = null!;
    private GlobalHotkeyManager _hotkeys = null!;
    private TrayIconService? _tray;
    private MainWindow _mainWindow = null!;
    private MainViewModel _mainViewModel = null!;
    private ThemeMode _appliedTheme = (ThemeMode)(-1);
    private string? _appliedReplace;
    private string? _appliedSend;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, MutexName, out var isFirstInstance);
        if (!isFirstInstance)
        {
            // Já existe uma instância: pede para ela mostrar a janela e encerra esta.
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch (Exception) { /* sem instância ouvindo */ }
            Shutdown();
            return;
        }

        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        new Thread(() =>
        {
            while (_showEvent.WaitOne())
                Dispatcher.BeginInvoke(ShowMainWindow);
        }) { IsBackground = true, Name = "QuickTranslate.ShowSignal" }.Start();

        DispatcherUnhandledException += (_, args) =>
        {
            _log.Error("Exceção não tratada na interface.", args.Exception);
            _notifier?.Show(NotificationKind.Error, "Ocorreu um erro inesperado. Detalhes no log (sem conteúdo de mensagens).");
            args.Handled = true;
        };

        Compose(e.Args);
    }

    private void Compose(string[] args)
    {
        var rawLog = new FileLog(Path.Combine(SettingsStore.DefaultDirectory, "quicktranslate.log"));
        var store = new SettingsStore(SettingsStore.DefaultPath, rawLog);
        store.Load();
        var settings = store.Current;

        _log = new SwitchableLog(rawLog, () => store.Current.Advanced.DiagnosticLog);
        _settings = new SettingsService(store, _log);

        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0";
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"QuickTranslate/{version}");

        var google = new GoogleTranslateEngine(http, () => TimeSpan.FromSeconds(_settings.Current.Advanced.RequestTimeoutSeconds));
        var translator = new TranslationService(new ITranslationEngine[] { google }, _log);

        _foreground = new WindowsForegroundService();
        _notifier = new OverlayNotifier(() => _settings.Current.General.ShowStatusOverlay);
        var consent = new ConsentPrompt();
        _workflow = new OutgoingTranslationWorkflow(
            _foreground, new WpfClipboardService(), new WindowsKeyboardInput(), translator, store, consent, _notifier, _log);

        _hotkeys = new GlobalHotkeyManager();
        _hotkeys.HotkeyPressed += id => _ = OnHotkeyAsync(id);
        _hotkeys.StatusChanged += UpdateWarning;

        var pages = new PageViewModel[]
        {
            new GeneralViewModel(_settings),
            new LanguagesViewModel(_settings),
            new EnginesViewModel(_settings, translator, consent),
            new HotkeysViewModel(_settings, _hotkeys),
            new AppsViewModel(_settings),
            new GlossaryViewModel(_settings),
            new PrivacyViewModel(_settings, translator),
            new AdvancedViewModel(_settings),
            new AboutViewModel(_settings),
        };
        _mainViewModel = new MainViewModel(pages);
        _mainWindow = new MainWindow(_mainViewModel, () => _settings.Current.General.CloseToTray);

        _tray = new TrayIconService(ShowMainWindow, ExitApplication, TrayStatusText);

        _settings.Changed += OnSettingsChanged;
        OnSettingsChanged();

        // Mantém o registro de inicialização apontando para o executável atual.
        if (settings.General.StartWithWindows)
        {
            try { AutostartService.SetEnabled(true); } catch (Exception ex) { _log.Warn("Falha ao atualizar a inicialização com o Windows: " + ex.GetType().Name); }
        }

        var startHidden = args.Contains("--tray", StringComparer.OrdinalIgnoreCase) || settings.General.StartMinimized;
        if (!startHidden) ShowMainWindow();

        if (store.RecoveredFromCorruption)
            _notifier.Show(NotificationKind.Warning, "As configurações estavam corrompidas e foram redefinidas (cópia guardada como settings.json.corrompido).");

        _log.Info($"QuickTranslate {version} iniciado.");
    }

    private void OnSettingsChanged()
    {
        var s = _settings.Current;

        if (s.General.Theme != _appliedTheme)
        {
            _appliedTheme = s.General.Theme;
            ThemeService.Apply(_appliedTheme);
        }

        var sendHotkey = s.Hotkeys.TranslateAndSendEnabled ? s.Hotkeys.TranslateAndSend : null;
        if (_appliedReplace != s.Hotkeys.TranslateReplace || _appliedSend != sendHotkey || _hotkeys.Status.Count == 0)
        {
            _appliedReplace = s.Hotkeys.TranslateReplace;
            _appliedSend = sendHotkey;
            _hotkeys.Register(HotkeyId.TranslateReplace, Parse(s.Hotkeys.TranslateReplace));
            _hotkeys.Register(HotkeyId.TranslateAndSend, Parse(sendHotkey));
        }
    }

    private static HotkeyGesture? Parse(string? text) =>
        HotkeyGesture.TryParse(text, out var g) ? g : null;

    private void UpdateWarning()
    {
        var failed = _hotkeys.Status.Values.FirstOrDefault(s => s.Gesture != null && !s.Registered);
        _mainViewModel.Warning = failed?.Message;
    }

    private async Task OnHotkeyAsync(HotkeyId id)
    {
        try
        {
            var current = _foreground.GetForeground();
            if (current != null && WindowsForegroundService.IsOwnProcess(current))
            {
                _notifier.Show(NotificationKind.Warning, "Use o atalho no aplicativo em que você está escrevendo, não nesta janela.");
                return;
            }

            await _workflow.RunAsync(sendAfter: id == HotkeyId.TranslateAndSend);
        }
        catch (Exception ex)
        {
            _log.Error("Falha inesperada no fluxo de tradução.", ex);
            _notifier.Show(NotificationKind.Error, "Falha ao traduzir: " + ex.Message);
        }
    }

    private string TrayStatusText()
    {
        var statuses = _hotkeys.Status;
        if (statuses.TryGetValue(HotkeyId.TranslateReplace, out var s) && s.Registered)
            return $"Traduzir: {s.Gesture}";
        return "Atalho indisponível — veja Atalhos";
    }

    public void ShowMainWindow()
    {
        if (!_mainWindow.IsVisible) _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized) _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private void ExitApplication()
    {
        _mainWindow.ExitRequested = true;
        _mainWindow.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _settings?.Flush();
            _hotkeys?.Dispose();
            _tray?.Dispose();
            _showEvent?.Dispose();
            _mutex?.ReleaseMutex();
            _mutex?.Dispose();
        }
        catch (Exception)
        {
            // Encerrando: nada a fazer.
        }

        base.OnExit(e);
    }
}
