using System.IO;
using System.Windows.Threading;
using QuickTranslate.Core.Diagnostics;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.App.Services;

/// <summary>Camada de aplicação sobre o <see cref="SettingsStore"/>: salva automaticamente (com debounce) e avisa mudanças.</summary>
public sealed class SettingsService
{
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly ILog _log;

    public SettingsService(SettingsStore store, ILog log)
    {
        Store = store;
        _log = log;
        _debounce.Tick += (_, _) => Flush();
    }

    public SettingsStore Store { get; }
    public AppSettings Current => Store.Current;

    /// <summary>Disparado a cada alteração (antes do salvamento).</summary>
    public event Action? Changed;

    public void NotifyChanged()
    {
        Changed?.Invoke();
        _debounce.Stop();
        _debounce.Start();
    }

    public void Flush()
    {
        _debounce.Stop();
        try
        {
            Store.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Não foi possível salvar as configurações.", ex);
        }
    }
}
