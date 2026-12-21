using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using QuickTranslate.Core.Workflow;

namespace QuickTranslate.App.Services;

/// <summary>
/// Área de transferência via WPF (executa sempre na thread de UI, STA). Faz backup "o melhor possível"
/// dos formatos: texto, HTML, RTF, imagens e lista de arquivos são preservados; formatos privados de
/// renderização tardia (delayed rendering) podem não ser restaurados.
/// </summary>
public sealed class WpfClipboardService : IClipboardService
{
    private sealed class Snapshot : IClipboardSnapshot
    {
        public List<(string Format, object Data)> Items { get; } = new();
    }

    private static Task<T> OnUi<T>(Func<T> action) =>
        Application.Current.Dispatcher.InvokeAsync(action).Task;

    public Task<IClipboardSnapshot> CaptureAsync() => OnUi<IClipboardSnapshot>(() =>
    {
        var snapshot = new Snapshot();
        IDataObject? data = Retry(Clipboard.GetDataObject);
        if (data == null) return snapshot;

        foreach (var format in data.GetFormats(false))
        {
            try
            {
                var value = data.GetData(format, false);
                switch (value)
                {
                    case string or string[] or byte[]:
                        snapshot.Items.Add((format, value));
                        break;
                    case MemoryStream ms:
                        snapshot.Items.Add((format, ms.ToArray()));
                        break;
                }
            }
            catch (Exception ex) when (ex is COMException or ExternalException or InvalidOperationException or ArgumentException)
            {
                // Formato não copiável: ignora.
            }
        }

        return snapshot;
    });

    public Task RestoreAsync(IClipboardSnapshot snapshot) => OnUi<object?>(() =>
    {
        var items = ((Snapshot)snapshot).Items;
        if (items.Count == 0)
        {
            Retry(() => { Clipboard.Clear(); return true; });
            return null;
        }

        var data = new DataObject();
        foreach (var (format, value) in items)
        {
            if (value is byte[] bytes) data.SetData(format, new MemoryStream(bytes), false);
            else data.SetData(format, value, false);
        }

        Retry(() => { Clipboard.SetDataObject(data, true); return true; });
        return null;
    });

    public Task SetTextAsync(string text, bool excludeFromHistory) => OnUi<object?>(() =>
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text);
        if (excludeFromHistory)
        {
            // Impede que o texto temporário vá para o histórico (Win+V) e para a nuvem da área de transferência.
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(BitConverter.GetBytes(1)));
            data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
            data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
        }

        Retry(() => { Clipboard.SetDataObject(data, true); return true; });
        return null;
    });

    public async Task<string?> GetTextAsync()
    {
        try
        {
            return await OnUi(() => Retry(() => Clipboard.ContainsText() ? Clipboard.GetText() : null)).ConfigureAwait(false);
        }
        catch (COMException)
        {
            return null;
        }
    }

    public async Task<string?> WaitForTextOtherThanAsync(string sentinel, int timeoutMs, CancellationToken ct)
    {
        // Relógio real: se a área de transferência estiver ocupada por outro processo, o limite continua valendo.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            string? text = null;
            try
            {
                text = await OnUi(() => Retry(() => Clipboard.ContainsText() ? Clipboard.GetText() : null)).ConfigureAwait(false);
            }
            catch (COMException)
            {
                // Ocupada por outro processo: tenta de novo até o tempo limite.
            }

            if (!string.IsNullOrEmpty(text) && text != sentinel) return text;
            if (clock.ElapsedMilliseconds >= timeoutMs) return null;
            await Task.Delay(25, ct).ConfigureAwait(false);
        }
    }

    /// <summary>A área de transferência pode estar momentaneamente travada por outro processo.</summary>
    private static T Retry<T>(Func<T> action)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return action();
            }
            catch (COMException) when (attempt < 8)
            {
                Thread.Sleep(25);
            }
        }
    }
}
