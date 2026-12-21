using System.Runtime.InteropServices;
using System.Windows;
using QuickTranslate.App.Services;
using QuickTranslate.Core.Hotkeys;
using QuickTranslate.Setup;

namespace QuickTranslate.Tests.Integration;

/// <summary>
/// Integração com o Windows real: registro de atalhos globais, área de transferência e atalhos (.lnk).
/// Não enviam teclas nem tocam em outros aplicativos. Os testes de área de transferência salvam e restauram o
/// conteúdo atual (somente formatos de texto/arquivos/imagem suportados pelo próprio serviço).
/// </summary>
[Collection("Windows")]
public class WindowsLayerIntegrationTests
{
    // Ctrl+Alt+Shift+F24 — combinação que nenhum aplicativo usa.
    private static readonly HotkeyGesture Rare = new(HotkeyModifiers.Control | HotkeyModifiers.Alt | HotkeyModifiers.Shift, 0x87);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    private const uint WM_HOTKEY = 0x0312;
    private static readonly IntPtr HwndMessage = new(-3);

    [Fact]
    public async Task Hotkey_registers_reports_conflicts_and_frees_on_dispose()
    {
        await WpfHost.RunSync(() =>
        {
            using var first = new GlobalHotkeyManager();
            var ok = first.Register(HotkeyId.TranslateReplace, Rare);
            Assert.True(ok.Registered, ok.Message);

            using (var second = new GlobalHotkeyManager())
            {
                var conflict = second.Register(HotkeyId.TranslateReplace, Rare);
                Assert.False(conflict.Registered);
                Assert.Contains("em uso", conflict.Message);
            }

            // Desativar libera a combinação para outro registro.
            first.Register(HotkeyId.TranslateReplace, null);
            using var third = new GlobalHotkeyManager();
            Assert.True(third.Register(HotkeyId.TranslateReplace, Rare).Registered);
        });

        // Depois do Dispose de todos, a combinação continua livre.
        await WpfHost.RunSync(() =>
        {
            using var again = new GlobalHotkeyManager();
            Assert.True(again.Register(HotkeyId.TranslateReplace, Rare).Registered);
        });
    }

    [Fact]
    public async Task Hotkey_message_raises_the_event_for_the_right_id_and_ignores_unknown_ids()
    {
        var pressed = new List<HotkeyId>();
        await WpfHost.Run(async () =>
        {
            using var manager = new GlobalHotkeyManager();
            manager.HotkeyPressed += pressed.Add;
            Assert.True(manager.Register(HotkeyId.TranslateIncoming, Rare).Registered);

            var sink = FindWindowEx(HwndMessage, IntPtr.Zero, null, "QuickTranslate.HotkeySink");
            Assert.NotEqual(IntPtr.Zero, sink);

            Assert.True(PostMessage(sink, WM_HOTKEY, (IntPtr)(int)HotkeyId.TranslateIncoming, IntPtr.Zero));
            Assert.True(PostMessage(sink, WM_HOTKEY, (IntPtr)999, IntPtr.Zero));
            await Task.Delay(300);
        });

        Assert.Equal(new[] { HotkeyId.TranslateIncoming }, pressed);
    }

    [Fact]
    public async Task Clipboard_service_sets_text_hides_it_from_history_and_restores_the_previous_content()
    {
        await WpfHost.Run(async () =>
        {
            var clipboard = new WpfClipboardService();
            var original = await clipboard.CaptureAsync();
            try
            {
                await clipboard.SetTextAsync("texto-de-teste-QT", excludeFromHistory: true);
                Assert.Equal("texto-de-teste-QT", await clipboard.GetTextAsync());

                var data = Clipboard.GetDataObject()!;
                Assert.True(data.GetDataPresent("CanIncludeInClipboardHistory"));
                Assert.True(data.GetDataPresent("CanUploadToCloudClipboard"));

                // Backup/restauração: grava outro texto, restaura o "snapshot" e confere.
                var snapshot = await clipboard.CaptureAsync();
                await clipboard.SetTextAsync("outro-texto", excludeFromHistory: false);
                await clipboard.RestoreAsync(snapshot);
                Assert.Equal("texto-de-teste-QT", await clipboard.GetTextAsync());
            }
            finally
            {
                await clipboard.RestoreAsync(original);
            }
        });
    }

    [Fact]
    public async Task Clipboard_wait_returns_new_text_and_times_out_otherwise()
    {
        await WpfHost.Run(async () =>
        {
            var clipboard = new WpfClipboardService();
            var original = await clipboard.CaptureAsync();
            try
            {
                await clipboard.SetTextAsync("sentinela-QT", excludeFromHistory: true);

                var started = DateTime.UtcNow;
                Assert.Null(await clipboard.WaitForTextOtherThanAsync("sentinela-QT", 250, CancellationToken.None));
                Assert.True(DateTime.UtcNow - started >= TimeSpan.FromMilliseconds(200));

                var waiting = clipboard.WaitForTextOtherThanAsync("sentinela-QT", 3000, CancellationToken.None);
                await Task.Delay(100);
                await clipboard.SetTextAsync("novo-QT", excludeFromHistory: true);
                Assert.Equal("novo-QT", await waiting);
            }
            finally
            {
                await clipboard.RestoreAsync(original);
            }
        });
    }

    [Fact]
    public void Foreground_service_reports_a_window_or_null_without_throwing()
    {
        var info = new WindowsForegroundService().GetForeground();
        if (info != null) Assert.False(string.IsNullOrWhiteSpace(info.ProcessName));
    }

    [Fact]
    public void Installer_environment_creates_a_real_shortcut_and_detects_no_running_app()
    {
        using var dir = new TempDir();
        var env = new WindowsInstallEnvironment();
        var target = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        var link = Path.Combine(dir.File("atalhos"), "QuickTranslate.lnk");
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);

        env.CreateShortcut(link, target, Environment.SystemDirectory, "teste");

        Assert.True(File.Exists(link));
        Assert.True(new FileInfo(link).Length > 0);
        Assert.False(env.IsAppRunning(dir.File("nao-instalado")));
    }
}

[CollectionDefinition("Windows", DisableParallelization = true)]
public sealed class WindowsCollection;
